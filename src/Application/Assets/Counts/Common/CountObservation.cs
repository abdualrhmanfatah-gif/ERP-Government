using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Domain.Assets.Enums;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.Assets.Counts.Common;

/// <summary>
/// The rules shared by recording and updating a count line: an unregistered found item
/// needs a description and a physical location and inherits no system data, and the
/// system snapshot beside an observation is read from the asset card (FR-085, FR-087).
/// </summary>
public static class CountObservation
{
    public sealed record SystemSnapshot(int? LocationId, int? EmployeeId, int? DepartmentId, AssetCondition? Condition);

    public static readonly SystemSnapshot EmptySnapshot = new(null, null, null, null);

    /// <summary>FR-087: refuses an unregistered item that lacks a description or a physical location.</summary>
    public static async Task<Result?> ValidateAsync(
        IApplicationDbContext context,
        int? assetId,
        string? unregisteredDescription,
        int? physicalLocationId,
        CancellationToken ct)
    {
        if (assetId is not null)
        {
            if (!await context.Assets.AnyAsync(a => a.Id == assetId, ct))
                return Result.Failure(
                    ErrorCodes.Assets.AssetNotFound, ErrorCategory.NotFound,
                    "الأصل غير موجود");

            return null;
        }

        if (string.IsNullOrWhiteSpace(unregisteredDescription))
            return Result.Failure(
                ErrorCodes.Assets.CountUnregisteredItemNeedsDescription, ErrorCategory.Validation,
                "الموجود غير المسجَّل يتطلب وصفاً",
                "UnregisteredDescription");

        if (physicalLocationId is null)
            return Result.Failure(
                ErrorCodes.Assets.CountUnregisteredItemNeedsLocation, ErrorCategory.Validation,
                "الموجود غير المسجَّل يتطلب موقعاً فعلياً",
                "PhysicalLocationId");

        if (!await context.Locations.AnyAsync(l => l.Id == physicalLocationId, ct))
            return Result.Failure(
                ErrorCodes.Assets.CountSourceInvalid, ErrorCategory.NotFound,
                "الموقع الفعلي غير موجود",
                "PhysicalLocationId");

        return null;
    }

    /// <summary>The system snapshot the count pins against the observation (FR-085).</summary>
    public static async Task<SystemSnapshot> SnapshotOfAsync(
        IApplicationDbContext context, int assetId, CancellationToken ct) =>
        await context.Assets
            .Where(a => a.Id == assetId)
            .Select(a => new SystemSnapshot(a.LocationId, a.EmployeeId, a.DepartmentId, a.Condition))
            .FirstOrDefaultAsync(ct)
        ?? EmptySnapshot;

    /// <summary>
    /// FR-085: the comparison of the observation against the snapshot. An unexamined or
    /// unverifiable line has no result yet; an unregistered item can never match a
    /// system record it does not have.
    /// </summary>
    public static bool? Match(
        int? assetId,
        AssetCountFoundState foundState,
        SystemSnapshot system,
        int? physicalLocationId,
        int? physicalEmployeeId,
        int? physicalDepartmentId,
        AssetCondition? physicalCondition) =>
        foundState switch
        {
            AssetCountFoundState.NotExamined => null,
            AssetCountFoundState.Unverifiable => null,
            AssetCountFoundState.NotFound => false,
            _ when assetId is null => false,
            _ => system.LocationId == physicalLocationId
                 && system.EmployeeId == physicalEmployeeId
                 && system.DepartmentId == physicalDepartmentId
                 && system.Condition == physicalCondition
        };
}
