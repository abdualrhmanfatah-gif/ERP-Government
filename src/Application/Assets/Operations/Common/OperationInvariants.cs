using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.Assets.Operations.Common;

/// <summary>
/// FR-099 and FR-022: what an operation may still become, and what it may contain.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="EnsureMutable"/> is the immutability rule. An operation that has executed
/// is a record of something that happened, so neither it nor any of its lines may be
/// edited or deleted; a reversed operation carries the same final facts, because only a
/// completed operation can be reversed. Every command that writes an operation or one
/// of its lines — and any future delete path — consults this guard before it touches
/// the row.
/// </para>
/// <para>
/// <see cref="EnsureNoDuplicateAsset"/> is the "once per asset inside one ordinary
/// operation" rule. Lines that have not bound an asset yet (a receipt line acquires
/// its asset at execution, FR-032) and unassigned placeholders cannot duplicate
/// anything, so only real, positive asset identifiers are compared.
/// </para>
/// </remarks>
public static class OperationInvariants
{
    /// <summary>
    /// Returns a refusal when the operation has executed — its facts are final —
    /// and null when it may still be edited.
    /// </summary>
    public static Result? EnsureMutable(AssetOperation operation)
    {
        if (operation.Status is AssetOperationStatus.Completed or AssetOperationStatus.Reversed)
        {
            return Result.Failure(
                ErrorCodes.Assets.OperationImmutable, ErrorCategory.BusinessRule,
                "أمر الأصل منفَّذ؛ حقائقه نهائية ولا يجوز تعديله أو حذفه");
        }

        return null;
    }

    /// <summary>
    /// Returns a refusal when the same asset appears twice among the lines of one
    /// operation, naming the asset that repeats; null otherwise.
    /// </summary>
    /// <param name="operation">The operation whose lines are being assembled.</param>
    /// <param name="assetIds">
    /// The asset identifier of every line considered so far, in the order they were
    /// added. Unbound lines may pass as null or as the unassigned default.
    /// </param>
    public static Result? EnsureNoDuplicateAsset(AssetOperation operation, IEnumerable<int?> assetIds)
    {
        var seen = new HashSet<int>();

        foreach (var assetId in assetIds)
        {
            if (assetId is not int id || id <= 0)
                continue;

            if (!seen.Add(id))
            {
                return Result.Failure(
                    ErrorCodes.Assets.OperationDuplicateAsset, ErrorCategory.BusinessRule,
                    $"لا يمكن تكرار الأصل رقم {id} داخل الأمر {operation.OperationNumber} يعالجه مرة واحدة",
                    nameof(AssetReceiptLine.AssetId));
            }
        }

        return null;
    }

    /// <summary>
    /// The store-aware form of <see cref="EnsureNoDuplicateAsset"/>: reads the asset of
    /// every line the operation itself holds, across all eight line tables, and applies
    /// the rule to them. Cost addition has no line table — its header names exactly one
    /// asset — so it cannot repeat one.
    /// </summary>
    /// <remarks>
    /// Line existence is asked of whichever line tables exist today — the same
    /// extension point the submit gate uses (FR-020), so a story that adds its own line
    /// table adds its own read here. The reads are scoped to this operation: FR-022
    /// forbids repeating an asset <em>inside</em> the ordinary operation that treats it
    /// once — another legitimate document's lines about the same asset are not
    /// duplicates (FR-019).
    /// </remarks>
    public static async Task<Result?> EnsureNoDuplicateAssetsAsync(
        IApplicationDbContext context,
        AssetOperation operation,
        CancellationToken ct = default)
    {
        var assetIds = new List<int?>();

        assetIds.AddRange(await context.AssetRegistrationLines
            .Where(l => l.AssetOperationId == operation.Id && l.AssetId > 0)
            .Select(l => (int?)l.AssetId)
            .ToListAsync(ct));

        assetIds.AddRange(await context.AssetReceiptLines
            .Where(l => l.AssetOperationId == operation.Id && l.AssetId != null && l.AssetId > 0)
            .Select(l => l.AssetId)
            .ToListAsync(ct));

        assetIds.AddRange(await context.AssetDepreciationLines
            .Where(l => l.AssetOperationId == operation.Id && l.AssetId > 0)
            .Select(l => (int?)l.AssetId)
            .ToListAsync(ct));

        assetIds.AddRange(await context.AssetTransferLines
            .Where(l => l.AssetOperationId == operation.Id && l.AssetId > 0)
            .Select(l => (int?)l.AssetId)
            .ToListAsync(ct));

        assetIds.AddRange(await context.AssetRevaluationLines
            .Where(l => l.AssetOperationId == operation.Id && l.AssetId > 0)
            .Select(l => (int?)l.AssetId)
            .ToListAsync(ct));

        assetIds.AddRange(await context.AssetImpairmentLines
            .Where(l => l.AssetOperationId == operation.Id && l.AssetId > 0)
            .Select(l => (int?)l.AssetId)
            .ToListAsync(ct));

        assetIds.AddRange(await context.AssetDisposalLines
            .Where(l => l.AssetOperationId == operation.Id && l.AssetId > 0)
            .Select(l => (int?)l.AssetId)
            .ToListAsync(ct));

        assetIds.AddRange(await context.AssetCountLines
            .Where(l => l.AssetOperationId == operation.Id && l.AssetId != null && l.AssetId > 0)
            .Select(l => l.AssetId)
            .ToListAsync(ct));

        return EnsureNoDuplicateAsset(operation, assetIds);
    }
}
