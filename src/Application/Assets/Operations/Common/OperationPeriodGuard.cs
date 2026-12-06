using ERP_Government.Application.Common.Errors;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;

namespace ERP_Government.Application.Assets.Operations.Common;

/// <summary>
/// FR-101, FR-102: the two date guards a reversal must pass before it exists — the
/// period the effect lands in must be open, and no later effect on the same asset may
/// be silently contradicted.
/// </summary>
public static class OperationPeriodGuard
{
    /// <summary>
    /// FR-101: refuses an operation bound to a locked fiscal period. The lookup follows
    /// the operation's own period binding rather than re-deriving a period from the
    /// date: that is the period its reversal writes into, and an operation with no
    /// period has no ledger landing spot to lock.
    /// </summary>
    public static async Task<Result?> EnsureOpenAsync(
        IApplicationDbContext context, AssetOperation operation, CancellationToken ct)
    {
        if (operation.FiscalPeriodId is not int periodId)
            return null;

        var period = await context.FiscalPeriods
            .FirstOrDefaultAsync(p => p.Id == periodId, ct);

        if (period is null || !period.IsLockedForPosting)
            return null;

        return Result.Failure(
            ErrorCodes.Assets.PeriodLocked, ErrorCategory.BusinessRule,
            "الفترة المالية مقفلة؛ يُمنع العكس داخلها",
            nameof(AssetOperation.FiscalPeriodId));
    }

    /// <summary>
    /// FR-102: an operation dated after the original and still live contradicts a
    /// backdated reversal, so the later correction must be handled first. Counts
    /// observe only (FR-090) and cancelled or already reversed documents carry no
    /// effect left, so neither blocks.
    /// </summary>
    public static async Task<Result?> EnsureNoConflictingLaterOperationAsync(
        IApplicationDbContext context, AssetOperation original, CancellationToken ct)
    {
        var assetIds = await AssetOperationScope.AssetIdsOfAsync(context, original.Id, ct);
        if (assetIds.Count == 0)
            return null;

        var touched = await AssetOperationScope.OperationIdsTouchingAsync(context, assetIds, ct);
        if (touched.Count == 0)
            return null;

        var blocked = await context.AssetOperations.AnyAsync(o =>
            touched.Contains(o.Id)
            && o.Id != original.Id
            && o.OperationDate > original.OperationDate
            && o.Status != AssetOperationStatus.Cancelled
            && o.Status != AssetOperationStatus.Reversed
            && o.OperationType != AssetOperationType.Count, ct);

        return blocked
            ? Result.Failure(
                ErrorCodes.Assets.ReversalNotAllowed, ErrorCategory.BusinessRule,
                "توجد عمليات لاحقة على نفس الأصول؛ عالج أثرها قبل عكس هذه العملية",
                nameof(AssetOperation.Id))
            : null;
    }
}
