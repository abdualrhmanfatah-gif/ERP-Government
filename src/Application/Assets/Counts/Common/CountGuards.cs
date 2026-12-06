using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.Assets.Counts.Common;

/// <summary>
/// The frozen scope of a count (FR-084, FR-085) and the load/freeze guards every count
/// use case repeats (FR-039e, FR-039f).
/// </summary>
public static class CountScope
{
    /// <summary>
    /// The scope exactly as it stood when the count started: the location and the
    /// department named, or the whole estate. Written once, never recomputed (FR-084).
    /// </summary>
    public static string Label(AssetCountType countType, string? locationName, string? departmentName)
    {
        if (locationName is null && departmentName is null)
            return countType == AssetCountType.Comprehensive
                ? "شامل — كل الأصول"
                : "كل الأصول";

        var parts = new List<string>(2);
        if (locationName is not null)
            parts.Add($"الموقع: {locationName}");
        if (departmentName is not null)
            parts.Add($"الإدارة: {departmentName}");

        return string.Join(" | ", parts);
    }

    /// <summary>FR-085: a partial count must name at least one scope dimension.</summary>
    public static bool HasScope(AssetCountType countType, int? locationId, int? departmentId) =>
        countType != AssetCountType.Partial || locationId.HasValue || departmentId.HasValue;
}

/// <summary>A count header with the operation whose status it mirrors.</summary>
public sealed record LoadedCount(AssetOperation Operation, AssetCount Count);

public static class CountGuard
{
    /// <summary>
    /// Loads the count and its operation, or returns null when there is no such count
    /// (the caller reports <c>Assets.CountNotFound</c> with its own message target).
    /// </summary>
    public static async Task<LoadedCount?> LoadAsync(
        IApplicationDbContext context,
        int assetOperationId,
        CancellationToken ct)
    {
        var operation = await context.AssetOperations
            .FirstOrDefaultAsync(o => o.Id == assetOperationId, ct);

        if (operation is null)
            return null;

        var count = await context.AssetCounts
            .FirstOrDefaultAsync(c => c.AssetOperationId == assetOperationId, ct);

        return count is null ? null : new LoadedCount(operation, count);
    }

    /// <summary>The failure every count use case reports for a missing document.</summary>
    public static Result NotFound() =>
        Result.Failure(
            ErrorCodes.Assets.CountNotFound, ErrorCategory.NotFound,
            "وثيقة الجرد غير موجودة");

    /// <summary>
    /// FR-039e: once the count is completed its header and every line are immutable, so
    /// a correction needs a separate document.
    /// </summary>
    public static Result? EnsureEditable(LoadedCount loaded) =>
        loaded.Operation.Status switch
        {
            AssetOperationStatus.Completed => Result.Failure(
                ErrorCodes.Assets.CountAlreadyCompleted, ErrorCategory.BusinessRule,
                "الجرد مكتمل؛ لا يمكن تعديل رأسه أو أسطره بعد الإكمال"),
            AssetOperationStatus.Cancelled or AssetOperationStatus.Reversed => Result.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.BusinessRule,
                $"الجرد في حالة {loaded.Operation.Status}؛ لا يمكن تعديله"),
            _ => null
        };

    /// <summary>
    /// FR-084a: review and completion are documented while the count is Approved, and
    /// neither of them changes the document status by itself.
    /// </summary>
    public static Result? EnsureApproved(LoadedCount loaded) =>
        loaded.Operation.Status switch
        {
            AssetOperationStatus.Approved => null,
            AssetOperationStatus.Completed => Result.Failure(
                ErrorCodes.Assets.CountAlreadyCompleted, ErrorCategory.BusinessRule,
                "الجرد مكتمل"),
            _ => Result.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.BusinessRule,
                "لا يمكن تنفيذ الإجراء إلا على جرد معتمد")
        };
}

