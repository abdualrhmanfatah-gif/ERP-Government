using ERP_Government.Domain.Assets.Enums;

namespace ERP_Government.Application.Assets.Common.Services;

public class InitialSourceGuardService(
    IApplicationDbContext context) : IInitialSourceGuardService
{
    /// <summary>
    /// DEP-034 / research D2: the unified <c>AssetOperation</c> record is the only
    /// permitted source for an asset ledger effect.
    /// </summary>
    private const string ValidSourceType = "AssetOperation";

    private static readonly HashSet<string> ValidSourceOperations = new(StringComparer.OrdinalIgnoreCase)
    {
        "Create",
        "Reverse"
    };

    public async Task<SourceGuardResult> GuardInitialSourceAsync(
        int assetId,
        string sourceType,
        int sourceId,
        int sourceAttempt,
        string sourceOperation,
        CancellationToken cancellationToken = default)
    {
        if (!string.Equals(sourceType, ValidSourceType, StringComparison.OrdinalIgnoreCase))
            return new SourceGuardResult(false, $"Unknown source type: {sourceType}.");

        if (!ValidSourceOperations.Contains(sourceOperation))
            return new SourceGuardResult(false, $"Unknown source operation: {sourceOperation}.");

        var asset = await context.Assets
            .FirstOrDefaultAsync(a => a.Id == assetId, cancellationToken);

        if (asset is null)
            return new SourceGuardResult(false, "Asset not found.");

        var operation = await context.AssetOperations
            .FirstOrDefaultAsync(o => o.Id == sourceId, cancellationToken);

        if (operation is null)
            return new SourceGuardResult(false, "Source operation not found.");

        // A reversal addresses an existing original; a create may not.
        if (string.Equals(sourceOperation, "Reverse", StringComparison.OrdinalIgnoreCase)
            && operation.ReversalOfOperationId is null)
        {
            return new SourceGuardResult(false, "A reversal must reference the original operation it reverses.");
        }

        if (string.Equals(sourceOperation, "Reverse", StringComparison.OrdinalIgnoreCase)
            && operation.ReversalOfOperationId == operation.Id)
        {
            return new SourceGuardResult(false, "An operation cannot be its own reversal.");
        }

        // The original is marked Reversed by the reversal's own completion, not by
        // the reversal's creation, so a second reversal is refused here rather than
        // allowed to post a second set of counter-lines (FR-022a). The operation
        // being guarded points at the same original, so it must be excluded or the
        // first reversal would refuse itself.
        if (string.Equals(sourceOperation, "Reverse", StringComparison.OrdinalIgnoreCase))
        {
            var alreadyReversed = await context.AssetOperations
                .AnyAsync(o => o.Id != operation.Id
                    && o.ReversalOfOperationId == operation.ReversalOfOperationId
                    && o.Status != AssetOperationStatus.Cancelled,
                    cancellationToken);

            if (alreadyReversed)
                return new SourceGuardResult(false, "The original operation has already been reversed.");
        }

        // An asset is created exactly once by its initial source; a second effective
        // recognition for the same card is refused (research, required new codes:
        // "second effective recognition for an asset"). The registration lines that
        // answer this precisely arrive with US1 (T055-T065); until they exist the
        // guard is deliberately fail-closed rather than silently permissive.
        if (string.Equals(sourceOperation, "Create", StringComparison.OrdinalIgnoreCase))
        {
            return new SourceGuardResult(
                false,
                "The initial-source duplicate check requires registration lines and is not available yet.");
        }

        return new SourceGuardResult(true);
    }
}
