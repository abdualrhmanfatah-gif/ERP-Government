using ERP_Government.Application.Accounting.Common;
using ERP_Government.Application.Accounting.Reports.Common;
using ERP_Government.Application.Common.Security;
using ERP_Government.Application.FinancialSettings.Common.Services;
using ERP_Government.Domain.Accounting.Entities;
using ERP_Government.Domain.Accounting.Enums;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.FinancialSettings.Enums;

namespace ERP_Government.Application.Accounting.Commands.JournalEntries.ReverseJournalEntry;

[Authorize(Policy = PermissionCodes.JournalEntriesReverse)]
public class ReverseJournalEntryCommand : IRequest<Result<int>>
{
    public int Id { get; init; }
    public string ReversalReason { get; init; } = string.Empty;
    public byte[] RowVersion { get; init; } = [];
}

public class ReverseJournalEntryCommandHandler(
    IApplicationDbContext context,
    IDocumentSequenceService documentSequenceService) : IRequestHandler<ReverseJournalEntryCommand, Result<int>>
{
    public async Task<Result<int>> Handle(
        ReverseJournalEntryCommand request,
        CancellationToken cancellationToken)
    {
        var original = await context.JournalEntries
            .FindAsync(request.Id, cancellationToken);

        if (original is null)
            return Result<int>.Failure(["Journal entry not found."]);

        // Optimistic concurrency check (T021)
        if (original.RowVersion.Length > 0 && !original.RowVersion.SequenceEqual(request.RowVersion))
            return Result<int>.Failure(["Conflict: journal entry was modified by another user. Reload and retry."]);

        // Validate lifecycle: only Posted entries can be reversed
        if (original.EntryStatus != EntryStatus.Posted)
            return Result<int>.Failure(["Only posted journal entries can be reversed."]);

        if (original.SourceType == "YearOpening" && original.SourceOperation == "Reverse")
            return Result<int>.Failure(["An opening-entry reversal cannot be reversed. Recreate the opening after re-closing its source fiscal year."]);

        // Validate not already reversed
        var alreadyReversed = await context.JournalEntries
            .AnyAsync(x => x.ReversalOfId == request.Id, cancellationToken);

        if (alreadyReversed)
            return Result<int>.Failure(["Journal entry has already been reversed."]);

        // Fiscal period control per Q1 A+C: reversal's period must be unlocked and year Open
        var period = await context.FiscalPeriods.FindAsync(original.PeriodId, cancellationToken);
        if (period is null)
            return Result<int>.Failure(["Fiscal period not found."]);
        if (period.IsLockedForPosting)
            return Result<int>.Failure(["Fiscal period is locked for posting."]);

        var fiscalYear = await context.FiscalYears.FindAsync(original.FiscalYearId, cancellationToken);
        if (fiscalYear is null)
            return Result<int>.Failure(["Fiscal year not found."]);
        if (fiscalYear.Status != FiscalYearStatus.Open)
            return Result<int>.Failure(["Fiscal year is not Open."]);

        var isOfficialYearOpening = FiscalYearBalanceResolver.IsYearOpeningJournal(original)
                                 && original.SourceOperation == "Create";
        if (isOfficialYearOpening)
        {
            var dependentFiscalYearIds = await context.FiscalYears
                .Where(year => year.StartDate >= fiscalYear.StartDate)
                .Select(year => year.Id)
                .ToListAsync(cancellationToken);

            if (await FiscalYearReversalGuard.HasUnreversedPostedEntriesAsync(
                    context,
                    dependentFiscalYearIds,
                    [original.Id],
                    cancellationToken))
            {
                return Result<int>.Failure([
                    "Cannot reverse the opening entry while this or a later fiscal year contains posted activity. " +
                    "Reverse downstream transactions and closings first."
                ]);
            }
        }

        // FR-020 (revised): finalized-period blocking handled by IsLockedForPosting check above (AccountBalances removed — DEP-026)

        // Get original lines
        var originalLines = await context.JournalEntryLines
            .Where(x => x.JournalEntryId == request.Id)
            .ToListAsync(cancellationToken);

        // Generate entry number via JRN sequence (atomic)
        var entryNumber = await documentSequenceService.GenerateNextNumberAsync("JournalEntry", cancellationToken);
        if (entryNumber.StartsWith("Error:", StringComparison.OrdinalIgnoreCase))
            return Result<int>.Failure([entryNumber]);

        // Create reversal journal entry — DocumentDate = original's date to stay within period range
        var reversalEntry = new JournalEntry
        {
            EntryNumber = entryNumber,
            Ref = $"Reversal of {original.EntryNumber}",
            DocumentDate = original.DocumentDate,
            PostingDate = original.DocumentDate,
            EntryType = original.EntryType,
            EntryStatus = EntryStatus.Posted,
            JournalId = original.JournalId,
            PeriodId = original.PeriodId,
            FiscalYearId = original.FiscalYearId,
            Narration = $"Reversal: {request.ReversalReason}",
            ReversalOfId = original.Id,
            ReversalReason = request.ReversalReason,
            PostedAt = DateTimeOffset.UtcNow,
            IsSystemGenerated = true,

            // Transfer provenance to reversal entry (T027)
            SourceType = original.SourceType,
            SourceId = original.SourceId,
            SourceAttempt = original.SourceAttempt,
            SourceOperation = "Reverse"
        };

        // Transfer PostingSnapshot to reversal entry (T027)
        if (original.PostingSnapshot is not null)
        {
            reversalEntry.PostingSnapshot = new PostingSnapshot
            {
                SchemaVersion = original.PostingSnapshot.SchemaVersion,
                BaseCurrencyId = original.PostingSnapshot.BaseCurrencyId,
                EffectiveDate = original.PostingSnapshot.EffectiveDate,
                Lines = original.PostingSnapshot.Lines.Select(l => new PostingSnapshotLine
                {
                    JournalEntryLineId = l.JournalEntryLineId,
                    CurrencyId = l.CurrencyId,
                    OriginalAmount = l.OriginalAmount,
                    BaseCurrencyId = l.BaseCurrencyId,
                    ExchangeRate = l.ExchangeRate,
                    ExchangeRateDate = l.ExchangeRateDate,
                    BaseAmount = l.BaseAmount
                }).ToList()
            };
        }

        context.JournalEntries.Add(reversalEntry);
        await context.SaveChangesAsync(cancellationToken);

        // Create reversal lines (swap debit/credit)
        foreach (var line in originalLines)
        {
            var reversalLine = new JournalEntryLine
            {
                JournalEntryId = reversalEntry.Id,
                Sequence = line.Sequence,
                AccountId = line.AccountId,
                Description = $"Reversal: {line.Description}",
                CurrencyId = line.CurrencyId,
                ExchangeRate = line.ExchangeRate,
                Debit = line.Credit, // Swap
                Credit = line.Debit, // Swap
                CostCenterId = line.CostCenterId
            };

            context.JournalEntryLines.Add(reversalLine);
        }

        // Keep a system opening entry in the posted ledger with its posted reversal so the
        // two entries net to zero. Other journal reversals retain the existing lifecycle.
        if (!isOfficialYearOpening)
        {
            original.EntryStatus = EntryStatus.Reversed;
        }

        // No asset special-case here (T010). Reversing an entry is a pure ledger
        // act; an asset operation's own reversal is a *new* operation created by the
        // assets module (FR-022a, research D16), which links back through
        // ReversalOfOperationId. Mutating asset state from here would create a
        // second owner of the lifecycle and a second source of truth about it.

        // Clear AccrualJournalEntryId if this entry was linked to a disbursement request
        var linkedDisbursementRequest = await context.DisbursementRequests
            .FirstOrDefaultAsync(d => d.AccrualJournalEntryId == original.Id, cancellationToken);
        if (linkedDisbursementRequest is not null)
        {
            linkedDisbursementRequest.AccrualJournalEntryId = null;
            linkedDisbursementRequest.LastModified = DateTimeOffset.UtcNow;
            linkedDisbursementRequest.LastModifiedBy = "System";
        }

        // FR-001 (revised): AccountBalances removed (DEP-026) — reversal lines themselves adjust live aggregation

        await context.SaveChangesAsync(cancellationToken);

        return Result<int>.Success(reversalEntry.Id);
    }
}

public class ReverseJournalEntryCommandValidator : AbstractValidator<ReverseJournalEntryCommand>
{
    public ReverseJournalEntryCommandValidator()
    {
        RuleFor(x => x.Id)
            .GreaterThan(0).WithMessage("Invalid journal entry ID.");

        RuleFor(x => x.ReversalReason)
            .NotEmpty().WithMessage("Reversal reason is required.")
            .MaximumLength(500).WithMessage("Reversal reason must not exceed 500 characters.");

        RuleFor(x => x.RowVersion)
            .NotEmpty().WithMessage("RowVersion is required for concurrency control.");
    }
}
