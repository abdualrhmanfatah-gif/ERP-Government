using ERP_Government.Application.FinancialSettings.Common.Services;
using ERP_Government.Domain.Accounting.Entities;
using ERP_Government.Domain.Accounting.Enums;
using ERP_Government.Domain.Events.Accounting;
using ERP_Government.Domain.FinancialSettings.Enums;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.Accounting.Commands.JournalEntries.CreateSystemJournalEntry;

public class CreateSystemJournalEntryCommand : IRequest<Result<int>>
{
    public string SourceType { get; init; } = string.Empty;
    public int SourceId { get; init; }
    public int SourceAttempt { get; init; }
    public string SourceOperation { get; init; } = string.Empty;
    public DateOnly DocumentDate { get; init; }
    public int PeriodId { get; init; }
    public int FiscalYearId { get; init; }
    public string? Narration { get; init; }
    public List<SystemJournalEntryLine> Lines { get; init; } = new();
}

public record SystemJournalEntryLine
{
    public int AccountId { get; init; }
    public string? Description { get; init; }
    public int CurrencyId { get; init; }
    public decimal ExchangeRate { get; init; } = 1;
    public decimal Debit { get; init; }
    public decimal Credit { get; init; }
    public int? CostCenterId { get; init; }
}

public class CreateSystemJournalEntryCommandHandler(
    IApplicationDbContext context,
    IDocumentSequenceService documentSequenceService) : IRequestHandler<CreateSystemJournalEntryCommand, Result<int>>
{
    private static readonly HashSet<string> ValidSourceTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        // DEP-034 / research D2: the unified AssetOperation record is the only
        // asset source type. The legacy AssetTransaction and
        // AssetOpeningBalanceBatch types pointed at tables this change deletes,
        // and AssetDepreciationRun is superseded by AssetOperation.
        "AssetOperation"
    };

    private static readonly HashSet<string> ValidSourceOperations = new(StringComparer.OrdinalIgnoreCase)
    {
        "Create",
        "Reverse"
    };

    public async Task<Result<int>> Handle(
        CreateSystemJournalEntryCommand request,
        CancellationToken cancellationToken)
    {
        if (!ValidSourceTypes.Contains(request.SourceType))
            return Result<int>.Failure([$"Unknown source type: {request.SourceType}."]);

        if (!ValidSourceOperations.Contains(request.SourceOperation))
            return Result<int>.Failure([$"Unknown source operation: {request.SourceOperation}."]);

        if (request.Lines.Count == 0)
            return Result<int>.Failure(["Journal entry must have at least one line."]);

        foreach (var line in request.Lines)
        {
            if (line.AccountId <= 0)
                return Result<int>.Failure(["All lines must have a valid account ID."]);

            if (line.Debit < 0 || line.Credit < 0)
                return Result<int>.Failure(["Debit and credit amounts must be non-negative."]);

            if (line.Debit == 0 && line.Credit == 0)
                return Result<int>.Failure(["Each line must have either a debit or credit amount."]);

            if (line.Debit > 0 && line.Credit > 0)
                return Result<int>.Failure(["Each line must have either a debit or credit, not both."]);
        }

        var totalDebit = request.Lines.Sum(l => l.Debit);
        var totalCredit = request.Lines.Sum(l => l.Credit);

        if (totalDebit != totalCredit)
            return Result<int>.Failure(["Journal entry must be balanced: total debit must equal total credit."]);

        var period = await context.FiscalPeriods
            .FindAsync(request.PeriodId, cancellationToken);

        if (period is null)
            return Result<int>.Failure(["Fiscal period not found."]);

        if (period.IsLockedForPosting)
            return Result<int>.Failure(["Fiscal period is locked for posting."]);

        var fiscalYear = await context.FiscalYears
            .FindAsync(request.FiscalYearId, cancellationToken);

        if (fiscalYear is null)
            return Result<int>.Failure(["Fiscal year not found."]);

        if (fiscalYear.Status != FiscalYearStatus.Open)
            return Result<int>.Failure(["Fiscal year is not Open."]);

        if (request.DocumentDate < period.StartDate || request.DocumentDate > period.EndDate)
            return Result<int>.Failure(["Document date must be within the fiscal period range."]);

        var entryNumber = await documentSequenceService.GenerateNextNumberAsync("JournalEntry", cancellationToken);
        if (entryNumber.StartsWith("Error:", StringComparison.OrdinalIgnoreCase))
            return Result<int>.Failure([entryNumber]);

        var entity = new JournalEntry
        {
            EntryNumber = entryNumber,
            DocumentDate = request.DocumentDate,
            EntryStatus = EntryStatus.Posted,
            PeriodId = request.PeriodId,
            FiscalYearId = request.FiscalYearId,
            Narration = request.Narration,
            IsSystemGenerated = true,
            SourceType = request.SourceType,
            SourceId = request.SourceId,
            SourceAttempt = request.SourceAttempt,
            SourceOperation = request.SourceOperation,
            PostedAt = DateTimeOffset.UtcNow,
            PostingDate = request.DocumentDate
        };

        context.JournalEntries.Add(entity);

        // FR-014g / research D20: the entry, its lines, and the posting
        // confirmation must commit together. The confirmation cannot be built
        // before the first save, because the journal id is database-generated
        // and the interceptor serialises events during SavingChanges — so an
        // event raised with copied ids before the save would permanently
        // serialise 0 and every waiting operation would hang in Approved
        // forever. One explicit transaction, two saves, one commit.
        var ownsTransaction = context.Database.CurrentTransaction is null;
        var transaction = context.Database.CurrentTransaction
            ?? await context.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            try
            {
                await context.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException)
            {
                // Race condition: another process created the same source entry.
                // Return the existing entry for idempotency.
                var existing = await context.JournalEntries
                    .FirstOrDefaultAsync(e =>
                        e.SourceType == request.SourceType &&
                        e.SourceId == request.SourceId &&
                        e.SourceAttempt == request.SourceAttempt &&
                        e.SourceOperation == request.SourceOperation,
                        cancellationToken);

                if (existing is not null)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return Result<int>.Success(existing.Id);
                }

                throw;
            }

            var sequence = 1;
            foreach (var line in request.Lines)
            {
                var journalEntryLine = new JournalEntryLine
                {
                    JournalEntryId = entity.Id,
                    Sequence = sequence++,
                    AccountId = line.AccountId,
                    Description = line.Description,
                    CurrencyId = line.CurrencyId,
                    ExchangeRate = line.ExchangeRate,
                    Debit = line.Debit,
                    Credit = line.Credit,
                    CostCenterId = line.CostCenterId
                };

                context.JournalEntryLines.Add(journalEntryLine);
            }

            await context.SaveChangesAsync(cancellationToken);

            // SourceEntityId is the journal id on purpose: the outbox
            // interceptor copies it into OutboxMessage.AggregateId, and a
            // confirmation is resolved by (journal id, JournalEntryPosted type)
            // — research D16.
            entity.AddDomainEvent(new JournalEntryPosted
            {
                SourceEntityId = entity.Id,
                OccurredAt = DateTimeOffset.UtcNow,
                JournalEntryId = entity.Id,
                JournalId = entity.Id,
                SourceType = request.SourceType,
                SourceId = request.SourceId,
                SourceAttempt = request.SourceAttempt,
                SourceOperation = request.SourceOperation
            });

            await context.SaveChangesAsync(cancellationToken);

            if (ownsTransaction)
                await transaction.CommitAsync(cancellationToken);

            return Result<int>.Success(entity.Id);
        }
        catch
        {
            if (ownsTransaction)
                await transaction.RollbackAsync(cancellationToken);

            throw;
        }
        finally
        {
            if (ownsTransaction)
                await transaction.DisposeAsync();
        }
    }
}
