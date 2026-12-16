using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.Assets.Operations.Common;

/// <summary>
/// The asset ↔ operation boundary read from the line tables: which assets an operation
/// touches, and which operations touch given assets (FR-102, FR-110).
/// </summary>
/// <remarks>
/// Every operation type keeps its own line table, so the mapping is a union over all
/// nine (cost addition keeps no line table — its header names the asset), and the
/// reversal document carries no line rows of its own (research, data-model
/// §15): it is reached through its original, which is why the callers close the set
/// under <c>ReversalOfOperationId</c>.
/// </remarks>
public static class AssetOperationScope
{
    /// <summary>The distinct assets named by any line of the operation.</summary>
    public static async Task<IReadOnlyList<int>> AssetIdsOfAsync(
        IApplicationDbContext context, int operationId, CancellationToken ct)
    {
        var ids = new List<int>();

        ids.AddRange(await context.AssetReceiptLines
            .Where(l => l.AssetId != null && l.AssetOperationId == operationId)
            .Select(l => l.AssetId!.Value).ToListAsync(ct));
        ids.AddRange(await context.AssetTransferLines
            .Where(l => l.AssetOperationId == operationId)
            .Select(l => l.AssetId).ToListAsync(ct));
        ids.AddRange(await context.AssetDisposalLines
            .Where(l => l.AssetOperationId == operationId)
            .Select(l => l.AssetId).ToListAsync(ct));
        ids.AddRange(await context.AssetRegistrationLines
            .Where(l => l.AssetOperationId == operationId)
            .Select(l => l.AssetId).ToListAsync(ct));
        ids.AddRange(await context.AssetCountLines
            .Where(l => l.AssetId != null && l.AssetOperationId == operationId)
            .Select(l => l.AssetId!.Value).ToListAsync(ct));
        ids.AddRange(await context.AssetRevaluationLines
            .Where(l => l.AssetOperationId == operationId)
            .Select(l => l.AssetId).ToListAsync(ct));
        ids.AddRange(await context.AssetImpairmentLines
            .Where(l => l.AssetOperationId == operationId)
            .Select(l => l.AssetId).ToListAsync(ct));
        ids.AddRange(await context.AssetDepreciationLines
            .Where(l => l.AssetOperationId == operationId)
            .Select(l => l.AssetId).ToListAsync(ct));
        // إضافة التكلفة (DEP-043): الرأس هو المستند، فالأصل يأتي منه مباشرة.
        ids.AddRange(await context.AssetCostAdditions
            .Where(h => h.AssetOperationId == operationId)
            .Select(h => h.AssetId).ToListAsync(ct));

        return ids.Distinct().ToList();
    }

    /// <summary>The distinct operations whose lines name any of the given assets.</summary>
    public static async Task<IReadOnlyList<int>> OperationIdsTouchingAsync(
        IApplicationDbContext context, IReadOnlyList<int> assetIds, CancellationToken ct)
    {
        if (assetIds.Count == 0)
            return [];

        var ids = new List<int>();

        ids.AddRange(await context.AssetReceiptLines
            .Where(l => l.AssetId != null && assetIds.Contains(l.AssetId.Value))
            .Select(l => l.AssetOperationId).ToListAsync(ct));
        ids.AddRange(await context.AssetTransferLines
            .Where(l => assetIds.Contains(l.AssetId))
            .Select(l => l.AssetOperationId).ToListAsync(ct));
        ids.AddRange(await context.AssetDisposalLines
            .Where(l => assetIds.Contains(l.AssetId))
            .Select(l => l.AssetOperationId).ToListAsync(ct));
        ids.AddRange(await context.AssetRegistrationLines
            .Where(l => assetIds.Contains(l.AssetId))
            .Select(l => l.AssetOperationId).ToListAsync(ct));
        ids.AddRange(await context.AssetCountLines
            .Where(l => l.AssetId != null && assetIds.Contains(l.AssetId.Value))
            .Select(l => l.AssetOperationId).ToListAsync(ct));
        ids.AddRange(await context.AssetRevaluationLines
            .Where(l => assetIds.Contains(l.AssetId))
            .Select(l => l.AssetOperationId).ToListAsync(ct));
        ids.AddRange(await context.AssetImpairmentLines
            .Where(l => assetIds.Contains(l.AssetId))
            .Select(l => l.AssetOperationId).ToListAsync(ct));
        ids.AddRange(await context.AssetDepreciationLines
            .Where(l => assetIds.Contains(l.AssetId))
            .Select(l => l.AssetOperationId).ToListAsync(ct));
        // إضافة التكلفة (DEP-043): الرأس هو المستند، فالأصل يُقرأ منه مباشرة.
        ids.AddRange(await context.AssetCostAdditions
            .Where(h => assetIds.Contains(h.AssetId))
            .Select(h => h.AssetOperationId).ToListAsync(ct));

        return ids.Distinct().ToList();
    }
}
