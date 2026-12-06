using ERP_Government.Application.Common.Errors;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Events.Assets;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.Accounting.Integration.Assets;

/// <summary>
/// FR-022a, FR-097: the lines of the entry a reversal asks for, derived from what the
/// original actually posted — negated whole when the entry belongs to the original
/// alone, and only the original's own share when the entry is shared.
/// </summary>
/// <remarks>
/// <para>
/// Nothing is copied from the original's line tables: the reversal derives from the
/// original and carries no line rows of its own (research, data-model §15). The
/// reversing amounts come from the committed entry, so a reversal can never disagree
/// with what the ledger already holds.
/// </para>
/// <para>
/// The negation swaps debit and credit on the source line's account, currency, and
/// rate: the rate is replayed, never recomputed (research D1).
/// </para>
/// </remarks>
public static class ReversalPostingLines
{
    public static async Task<Result<IReadOnlyList<AssetOperationEntryLine>>> DeriveAsync(
        IApplicationDbContext context,
        AssetOperation original,
        CancellationToken ct)
    {
        var links = await context.AssetOperationJournalEntries
            .Where(l => l.AssetOperationId == original.Id)
            .ToListAsync(ct);

        // FR-097: when this operation holds allocation rows, its effect is a share of a
        // shared entry — reverse exactly those shares, never the entry whole.
        var ownShares = links
            .Where(l => l.LinkPurpose == AssetJournalLinkPurpose.Allocation
                        && l.JournalEntryLineId is not null
                        && l.AllocatedBaseAmount is not null)
            .ToList();

        if (ownShares.Count > 0)
            return await NegateSharesAsync(context, ownShares, ct);

        var produced = links.FirstOrDefault(l => l.LinkPurpose == AssetJournalLinkPurpose.ProducedEntry);
        if (produced is null)
            return Failure(
                ErrorCodes.Assets.ReversalNotAllowed, ErrorCategory.BusinessRule,
                "لا يوجد أثر مالي منشور لهذه العملية يمكن عكسه");

        return await NegateEntryAsync(context, produced.JournalEntryId, original.Id, ct);
    }

    /// <summary>
    /// The operation's own allocations: one reversing line per source line, carrying
    /// the summed share and the source line's direction swapped.
    /// </summary>
    private static async Task<Result<IReadOnlyList<AssetOperationEntryLine>>> NegateSharesAsync(
        IApplicationDbContext context,
        IEnumerable<AssetOperationJournalEntry> shares,
        CancellationToken ct)
    {
        var lines = new List<AssetOperationEntryLine>();

        foreach (var group in shares.GroupBy(s => s.JournalEntryLineId!.Value))
        {
            var source = await context.JournalEntryLines
                .FirstOrDefaultAsync(l => l.Id == group.Key, ct);

            if (source is null)
                return Failure(
                    ErrorCodes.Assets.AllocationShareNotReversible, ErrorCategory.BusinessRule,
                    "سطر القيد المخصَّص لهذه العملية غير موجود؛ لا يمكن اشتقاق العكس");

            var amount = group.Sum(s => s.AllocatedBaseAmount!.Value);
            if (amount <= 0)
                return Failure(
                    ErrorCodes.Assets.AllocationShareNotReversible, ErrorCategory.BusinessRule,
                    "حصة العملية المخصَّصة لا تقبل العكس");

            if (Swap(source, amount) is { } reversed)
                lines.Add(reversed);
        }

        if (lines.Count == 0)
            return Failure(
                ErrorCodes.Assets.AllocationShareNotReversible, ErrorCategory.BusinessRule,
                "لا توجد حصة مالية معكوسة لهذه العملية");

        return Result<IReadOnlyList<AssetOperationEntryLine>>.Success(lines);
    }

    /// <summary>
    /// The entry the original produced whole — minus any share another operation has
    /// allocated out of it, so a shared entry is never reversed through this operation
    /// beyond what this operation owns (FR-097).
    /// </summary>
    private static async Task<Result<IReadOnlyList<AssetOperationEntryLine>>> NegateEntryAsync(
        IApplicationDbContext context,
        int journalEntryId,
        int originalOperationId,
        CancellationToken ct)
    {
        var sourceLines = await context.JournalEntryLines
            .Where(l => l.JournalEntryId == journalEntryId)
            .OrderBy(l => l.Sequence)
            .ToListAsync(ct);

        if (sourceLines.Count == 0)
            return Failure(
                ErrorCodes.Assets.ReversalNotAllowed, ErrorCategory.BusinessRule,
                "القيد المنتج لهذه العملية فارغ؛ لا يمكن عكسه");

        var othersById = await context.AssetOperationJournalEntries
            .Where(l => l.JournalEntryId == journalEntryId
                        && l.LinkPurpose == AssetJournalLinkPurpose.Allocation
                        && l.AssetOperationId != originalOperationId
                        && l.JournalEntryLineId != null
                        && l.AllocatedBaseAmount != null)
            .GroupBy(l => l.JournalEntryLineId!.Value)
            .Select(g => new { LineId = g.Key, Total = g.Sum(x => x.AllocatedBaseAmount!.Value) })
            .ToDictionaryAsync(g => g.LineId, g => g.Total, ct);

        var lines = new List<AssetOperationEntryLine>();

        foreach (var source in sourceLines)
        {
            var others = othersById.GetValueOrDefault(source.Id, 0m);
            var gross = source.Debit > 0 ? source.Debit : source.Credit;
            var share = gross - others;

            if (share < 0)
                return Failure(
                    ErrorCodes.Assets.AllocationShareNotReversible, ErrorCategory.BusinessRule,
                    "حصص العمليات الأخرى تتجاوز مبلغ السطر؛ لا يمكن اشتقاق عكس آمن");

            if (share == 0)
                continue;

            if (Swap(source, share) is { } reversed)
                lines.Add(reversed);
        }

        if (lines.Count == 0)
            return Failure(
                ErrorCodes.Assets.AllocationShareNotReversible, ErrorCategory.BusinessRule,
                "لا تبقّى في القيد من حصة هذه العملية يمكن عكسها");

        return Result<IReadOnlyList<AssetOperationEntryLine>>.Success(lines);
    }

    /// <summary>The source line with its direction inverted and the given amount on it.</summary>
    private static AssetOperationEntryLine? Swap(Domain.Accounting.Entities.JournalEntryLine source, decimal amount) =>
        source.Debit > 0
            ? new AssetOperationEntryLine
            {
                AccountId = source.AccountId,
                CurrencyId = source.CurrencyId,
                ExchangeRate = source.ExchangeRate,
                Debit = 0m,
                Credit = amount,
                Description = ReverseLabel(source.Description),
                CostCenterId = source.CostCenterId
            }
            : source.Credit > 0
                ? new AssetOperationEntryLine
                {
                    AccountId = source.AccountId,
                    CurrencyId = source.CurrencyId,
                    ExchangeRate = source.ExchangeRate,
                    Debit = amount,
                    Credit = 0m,
                    Description = ReverseLabel(source.Description),
                    CostCenterId = source.CostCenterId
                }
                : null;

    private static string? ReverseLabel(string? sourceDescription) =>
        sourceDescription is null ? null : $"عكس — {sourceDescription}";

    private static Result<IReadOnlyList<AssetOperationEntryLine>> Failure(
        string code, ErrorCategory category, string message) =>
        Result<IReadOnlyList<AssetOperationEntryLine>>.Failure(code, category, message);
}
