using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Domain.Assets.Entities;

namespace ERP_Government.Application.Assets.Transfers.Common;

/// <summary>
/// The validation both <c>CreateTransfer</c> and <c>UpdateTransfer</c> share
/// (FR-052, FR-053): the requested lines are checked against the cards they
/// name, then materialised with the destination each caller actually expressed.
/// </summary>
internal static class TransferDraft
{
    /// <summary>
    /// Builds the stored lines for a draft transfer, or the first refusal:
    /// at least one line, no asset twice, every asset present, every specified
    /// destination an existing dimension, and at least one dimension that
    /// changes (FR-053).
    /// </summary>
    public static async Task<Result<IReadOnlyList<AssetTransferLine>>> BuildLinesAsync(
        IApplicationDbContext context,
        int assetOperationId,
        IReadOnlyList<TransferLineInput>? lines,
        string fieldName,
        CancellationToken ct)
    {
        if (lines is null || lines.Count == 0)
            return Result<IReadOnlyList<AssetTransferLine>>.Failure(
                ErrorCodes.Request.ValidationFailed, ErrorCategory.Validation,
                "لا يمكن حفظ نقل دون أسطر.", fieldName);

        if (lines.GroupBy(l => l.AssetId).Any(g => g.Count() > 1))
            return Result<IReadOnlyList<AssetTransferLine>>.Failure(
                ErrorCodes.Request.ValidationFailed, ErrorCategory.Validation,
                "لا يمكن تكرار الأصل نفسه في النقل الواحد.", fieldName);

        var assetIds = lines.Select(l => l.AssetId).Distinct().ToList();
        var cards = await context.Assets
            .Where(a => assetIds.Contains(a.Id))
            .ToListAsync(ct);
        var cardsById = cards.ToDictionary(a => a.Id);

        var missingAsset = assetIds.FirstOrDefault(id => !cardsById.ContainsKey(id));
        if (missingAsset != 0)
            return Result<IReadOnlyList<AssetTransferLine>>.Failure(
                ErrorCodes.Assets.AssetNotFound, ErrorCategory.NotFound,
                "الأصل غير موجود.", fieldName);

        var invalidDimension = await FindUnknownDimensionAsync(context, lines, ct);
        if (invalidDimension is not null)
            return Result<IReadOnlyList<AssetTransferLine>>.Failure(
                ErrorCodes.Request.ValidationFailed, ErrorCategory.Validation,
                invalidDimension, fieldName);

        var built = new List<AssetTransferLine>(lines.Count);
        for (var i = 0; i < lines.Count; i++)
        {
            var input = lines[i];
            var card = cardsById[input.AssetId];

            var (locationId, employeeId, departmentId) = TransferLineFactory.Resolve(
                card.LocationId, card.EmployeeId, card.DepartmentId, input);

            if (!TransferLineFactory.ChangesAnyDimension(
                    card.LocationId, card.EmployeeId, card.DepartmentId,
                    locationId, employeeId, departmentId))
                return Result<IReadOnlyList<AssetTransferLine>>.Failure(
                    ErrorCodes.Assets.TransferNoDimensionChanged, ErrorCategory.BusinessRule,
                    $"الأصل في السطر {i + 1} لا يغيّر أي بُعد من أبعاد العهدة.",
                    fieldName);

            built.Add(new AssetTransferLine
            {
                AssetOperationId = assetOperationId,
                LineNumber = i + 1,
                AssetId = card.Id,
                FromLocationId = card.LocationId,
                FromEmployeeId = card.EmployeeId,
                FromDepartmentId = card.DepartmentId,
                ToLocationId = locationId,
                ToEmployeeId = employeeId,
                ToDepartmentId = departmentId,
                Notes = string.IsNullOrWhiteSpace(input.Notes) ? null : input.Notes.Trim()
            });
        }

        return Result<IReadOnlyList<AssetTransferLine>>.Success(built);
    }

    private static async Task<string?> FindUnknownDimensionAsync(
        IApplicationDbContext context,
        IReadOnlyList<TransferLineInput> lines,
        CancellationToken ct)
    {
        var locations = lines.Where(l => l.ToLocation.IsSpecified && l.ToLocation.Value is not null)
            .Select(l => l.ToLocation.Value!.Value).Distinct().ToList();
        var employees = lines.Where(l => l.ToEmployee.IsSpecified && l.ToEmployee.Value is not null)
            .Select(l => l.ToEmployee.Value!.Value).Distinct().ToList();
        var departments = lines.Where(l => l.ToDepartment.IsSpecified && l.ToDepartment.Value is not null)
            .Select(l => l.ToDepartment.Value!.Value).Distinct().ToList();

        if (locations.Count > 0
            && await context.Locations
                .CountAsync(x => locations.Contains(x.Id), ct) != locations.Count)
            return "وجهة نقل إلى موقع غير موجود.";

        if (employees.Count > 0
            && await context.Employees
                .CountAsync(x => employees.Contains(x.Id), ct) != employees.Count)
            return "وجهة نقل إلى موظف غير موجود.";

        if (departments.Count > 0
            && await context.OrganizationalUnits
                .CountAsync(x => departments.Contains(x.Id), ct) != departments.Count)
            return "وجهة نقل إلى إدارة غير موجودة.";

        return null;
    }
}
