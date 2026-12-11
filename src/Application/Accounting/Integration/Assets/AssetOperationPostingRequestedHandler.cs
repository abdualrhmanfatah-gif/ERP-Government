using ERP_Government.Application.Accounting.Commands.JournalEntries.CreateSystemJournalEntry;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Events.Assets;
using ERP_Government.Domain.FinancialSettings.Enums;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.Accounting.Integration.Assets;

/// <summary>
/// Produces the entry an approved asset operation asked for, inside one transaction
/// (FR-014g, FR-014a, FR-013d, T043).
/// </summary>
/// <remarks>
/// <para>
/// Everything this handler writes is decided from the <em>operation row</em> — its
/// type, its required effect, its reversal flag — never from the request payload
/// alone: the payload is validated against that derived identity, so a request cannot
/// make the ledger write a tuple the operation does not own (research D16).
/// </para>
/// <para>
/// The guard runs as the first read <em>inside</em> the entry-writing transaction
/// (T092). The execute path already read the row when it raised this request, so
/// reading it again here observes a cancellation that committed in between, and the
/// abort happens before any financial write — a cancelled operation is never given an
/// entry (FR-013d).
/// </para>
/// <para>
/// A failure is thrown rather than returned, so the outbox processor records the code
/// and the Arabic message on the message itself and the processing indicator reports
/// the stage as needing intervention: an abort is surfaced, never silent (FR-014i).
/// </para>
/// </remarks>
public class AssetOperationPostingRequestedHandler(
    IApplicationDbContext context,
    ISender sender) : INotificationHandler<AssetOperationPostingRequested>
{
    public async Task Handle(AssetOperationPostingRequested request, CancellationToken ct)
    {
        // SqlServerRetryingExecutionStrategy (enabled by Aspire's SQL Server
        // enrichment) rejects user-initiated transactions outside its own retry
        // scope, so the whole transactional unit runs through the strategy.
        var strategy = context.Database.CreateExecutionStrategy();
        var result = await strategy.ExecuteAsync(
            c => WriteAsync(request, c), ct);

        if (!result.Succeeded)
            throw new AssetOperationPostingException(
                result.Code ?? ErrorCodes.Request.InternalError,
                result.Message ?? "تعذّر ترحيل أثر العملية إلى دفتر الأستاذ");
    }

    private async Task<Result<int>> WriteAsync(AssetOperationPostingRequested request, CancellationToken ct)
    {
        // One transaction spans the guard, the entry, its lines, the confirmation the
        // entry command raises, and the link row, so a failure or a cancel can never
        // leave a partially written effect behind (FR-014g, research D20).
        await using var transaction = await context.Database.BeginTransactionAsync(ct);

        // T092 / FR-013d: read the row again, inside this transaction, before anything
        // financial is written. AsNoTracking is deliberate — a tracked instance would
        // hand back the state read at request time instead of the committed state.
        var operation = await context.AssetOperations
            .AsNoTracking()
            .FirstOrDefaultAsync(o => o.Id == request.AssetOperationId, ct);

        if (operation is null)
            return Result<int>.Failure(
                ErrorCodes.Request.NotFound, ErrorCategory.NotFound,
                "أمر الأصل غير موجود");

        if (operation.Status == AssetOperationStatus.Cancelled)
            return Result<int>.Failure(
                ErrorCodes.Assets.OperationCancelled, ErrorCategory.BusinessRule,
                "أمر الأصل ملغى؛ لا ينشأ له قيد محاسبي");

        var effect = operation.RequiredEffect();
        var attempt = AssetOperationLedgerSource.AttemptFor(effect);
        var sourceOperation = operation.ReversalOfOperationId.HasValue
            ? AssetOperationLedgerSource.Reverse
            : AssetOperationLedgerSource.Create;

        // Idempotency: a redelivered request reuses the entry the source tuple already
        // identifies instead of creating a second one. This also covers a request that
        // was re-driven after the entry committed but the message never marked itself
        // processed (research D16, FR-014h).
        var existing = await FindByTupleAsync(operation.Id, attempt, sourceOperation, ct);
        if (existing is not null)
        {
            await EnsureLinkAsync(operation.Id, existing.Id, effect, ct);
            await transaction.CommitAsync(ct);
            return Result<int>.Success(existing.Id);
        }

        if (operation.Status != AssetOperationStatus.Approved)
            return Result<int>.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.BusinessRule,
                "لا يمكن الترحيل إلا لأمر معتمد");

        if (!operation.HasLedgerEffect())
            return Result<int>.Failure(
                ErrorCodes.Request.InternalError, ErrorCategory.Internal,
                "طُلب ترحيل لأمر لا يملك أثراً مالياً");

        if (request.Effect != effect
            || request.SourceAttempt != attempt
            || !string.Equals(request.SourceOperation, sourceOperation, StringComparison.Ordinal))
            return Result<int>.Failure(
                ErrorCodes.Request.InternalError, ErrorCategory.Internal,
                "بيانات طلب الترحيل لا تتوافق مع هوية أثر الأمر");

        if (operation.FiscalPeriodId is null)
            return Result<int>.Failure(
                ErrorCodes.Request.InternalError, ErrorCategory.Internal,
                "أمر مالي بلا فترة مالية؛ لا يمكن إنشاء القيد");

        if (request.Lines.Count == 0)
            return Result<int>.Failure(
                ErrorCodes.Assets.OperationHasNoLines, ErrorCategory.BusinessRule,
                "لا يمكن إنشاء قيد محاسبي بلا أسطر");

        var periodId = operation.FiscalPeriodId.Value;
        var period = await context.FiscalPeriods
            .FirstOrDefaultAsync(p => p.Id == periodId, ct);

        if (period is null)
            return Result<int>.Failure(
                ErrorCodes.Request.NotFound, ErrorCategory.NotFound,
                "الفترة المالية غير موجودة");

        if (period.IsLockedForPosting)
            return Result<int>.Failure(
                ErrorCodes.Assets.PeriodLocked, ErrorCategory.BusinessRule,
                "الفترة المالية مغلقة للترحيل");

        var fiscalYear = await context.FiscalYears
            .FirstOrDefaultAsync(y => y.Id == period.FiscalYearId, ct);

        if (fiscalYear is null)
            return Result<int>.Failure(
                ErrorCodes.Request.NotFound, ErrorCategory.NotFound,
                "السنة المالية غير موجودة");

        if (fiscalYear.Status != FiscalYearStatus.Open)
            return Result<int>.Failure(
                ErrorCodes.Assets.PeriodLocked, ErrorCategory.BusinessRule,
                "السنة المالية غير مفتوحة للترحيل");

        if (request.OperationDate < period.StartDate || request.OperationDate > period.EndDate)
            return Result<int>.Failure(
                ErrorCodes.Assets.PeriodLocked, ErrorCategory.BusinessRule,
                "تاريخ الأمر خارج نطاق الفترة المالية");

        // The only way an asset effect reaches the ledger: the system entry command
        // owns balance, line, period, and idempotency rules for every caller (DEP-034).
        var created = await sender.Send(new CreateSystemJournalEntryCommand
        {
            SourceType = AssetOperationLedgerSource.SourceType,
            SourceId = operation.Id,
            SourceAttempt = attempt,
            SourceOperation = sourceOperation,
            DocumentDate = request.OperationDate,
            PeriodId = period.Id,
            FiscalYearId = fiscalYear.Id,
            Narration = request.Narration,
            Lines = request.Lines
                .Select(line => new SystemJournalEntryLine
                {
                    AccountId = line.AccountId,
                    CurrencyId = line.CurrencyId,
                    ExchangeRate = line.ExchangeRate,
                    Debit = line.Debit,
                    Credit = line.Credit,
                    Description = line.Description,
                    CostCenterId = line.CostCenterId
                })
                .ToList()
        }, ct);

        if (!created.Succeeded)
            return Result<int>.Failure(
                ErrorCodes.Request.InternalError, ErrorCategory.Internal,
                $"تعذّر إنشاء القيد المحاسبي لطلب الترحيل: {string.Join("; ", created.Errors)}");

        await EnsureLinkAsync(operation.Id, created.Value, effect, ct);

        await transaction.CommitAsync(ct);
        return Result<int>.Success(created.Value);
    }

    /// <summary>
    /// The ledger source tuple is the entry's identity, so the lookup is exactly the
    /// unique index the ledger enforces on it — never a match on the operation id
    /// alone, which other modules' entries share (research D16).
    /// </summary>
    private async Task<Domain.Accounting.Entities.JournalEntry?> FindByTupleAsync(
        int operationId, int attempt, string sourceOperation, CancellationToken ct) =>
        await context.JournalEntries
            .AsNoTracking()
            .FirstOrDefaultAsync(e =>
                e.SourceType == AssetOperationLedgerSource.SourceType
                && e.SourceId == operationId
                && e.SourceAttempt == attempt
                && e.SourceOperation == sourceOperation, ct);

    /// <summary>
    /// The produced-entry link, written once per operation and effect. It carries no
    /// allocation detail, so all four allocation fields stay null and the row is
    /// admitted by the single OR-joined shape constraint (FR-092, research D19).
    /// </summary>
    private async Task EnsureLinkAsync(
        int operationId, int journalId, AssetJournalEntryType effect, CancellationToken ct)
    {
        var alreadyLinked = await context.AssetOperationJournalEntries.AnyAsync(l =>
            l.AssetOperationId == operationId
            && l.LinkPurpose == AssetJournalLinkPurpose.ProducedEntry
            && l.JournalEntryType == effect, ct);

        if (alreadyLinked) return;

        context.AssetOperationJournalEntries.Add(new AssetOperationJournalEntry
        {
            AssetOperationId = operationId,
            JournalEntryId = journalId,
            LinkPurpose = AssetJournalLinkPurpose.ProducedEntry,
            JournalEntryType = effect
        });

        await context.SaveChangesAsync(ct);
    }
}

/// <summary>
/// The posting path aborted. The outbox processor keeps <c>Code</c> in the message's
/// error record and the raw text under its id, so the abort is visible to the operator
/// without ever being shown as a raw exception (FR-013d, FR-014i).
/// </summary>
public sealed class AssetOperationPostingException(string code, string arabicMessage)
    : Exception($"{code}: {arabicMessage}")
{
    public string Code { get; } = code;
}
