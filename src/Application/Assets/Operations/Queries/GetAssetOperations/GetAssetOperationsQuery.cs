using ERP_Government.Application.Assets.Operations.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;

namespace ERP_Government.Application.Assets.Operations.Queries.GetAssetOperations;

/// <summary>
/// The cross-type operations list (contracts §2.1). The route is gated by the shared
/// <c>AssetOperations.View</c>; the rows are filtered server-side to the types whose
/// <c>{Type}.View</c> the caller holds (DEP-036).
/// </summary>
[Authorize(Policy = PermissionCodes.AssetOperationsView)]
public record GetAssetOperationsQuery(
    string? Search = null,
    AssetOperationType? Type = null,
    AssetOperationStatus? Status = null,
    DateOnly? FromDate = null,
    DateOnly? ToDate = null,
    int? AssetId = null,
    int? AssetGroupId = null,
    int? OrganizationalUnitId = null,
    int? CreatedById = null,
    int? ApprovedById = null,
    int Page = 1,
    int PageSize = 20) : IRequest<PaginatedList<AssetOperationListResponse>>;

public record AssetOperationListResponse(
    int AssetOperationId,
    string OperationNumber,
    AssetOperationType OperationType,
    AssetOperationStatus Status,
    DateOnly OperationDate,
    int? FiscalPeriodId,
    int? CreatedByUserId,
    string? CreatedByName,
    int? ApprovedByUserId,
    string? ApprovedByName,
    int? OrganizationalUnitId,
    string? OrganizationalUnitName,
    int LineCount,
    bool HasReversal,
    DateTimeOffset? LastModified);

public class GetAssetOperationsQueryHandler(
    IApplicationDbContext context,
    AssetOperationAccessFilter accessFilter)
    : IRequestHandler<GetAssetOperationsQuery, PaginatedList<AssetOperationListResponse>>
{
    public async Task<PaginatedList<AssetOperationListResponse>> Handle(
        GetAssetOperationsQuery request,
        CancellationToken cancellationToken)
    {
        var page = Math.Max(request.Page, 1);
        var pageSize = Math.Clamp(request.PageSize, 1, 100);

        var allowedTypes = await accessFilter.AllowedTypesAsync(AssetOperationAction.View);
        if (allowedTypes.Count == 0)
            return new PaginatedList<AssetOperationListResponse>([], 0, page, pageSize);

        IQueryable<AssetOperation> query = context.AssetOperations
            .AsNoTracking()
            .Where(o => allowedTypes.Contains(o.OperationType));

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var search = request.Search.Trim().ToLower();
            query = query.Where(o =>
                o.OperationNumber.ToLower().Contains(search)
                || (o.Reason != null && o.Reason.ToLower().Contains(search))
                || (o.Notes != null && o.Notes.ToLower().Contains(search)));
        }

        if (request.Type is { } type)
            query = query.Where(o => o.OperationType == type);

        if (request.Status is { } status)
            query = query.Where(o => o.Status == status);

        if (request.FromDate is { } fromDate)
            query = query.Where(o => o.OperationDate >= fromDate);

        if (request.ToDate is { } toDate)
            query = query.Where(o => o.OperationDate <= toDate);

        if (request.CreatedById is { } createdById)
        {
            var creator = createdById.ToString();
            query = query.Where(o => o.CreatedBy == creator);
        }

        if (request.ApprovedById is { } approvedById)
            query = query.Where(o => o.ApprovedById == approvedById);

        if (request.OrganizationalUnitId is { } organizationalUnitId)
        {
            query = query.Where(o => context.Users.Any(u =>
                u.DepartmentId == organizationalUnitId && u.Id.ToString() == o.CreatedBy));
        }

        if (request.AssetId is { } assetId)
        {
            query = query.Where(o =>
                context.AssetRegistrationLines.Any(l => l.AssetOperationId == o.Id && l.AssetId == assetId)
                || context.AssetTransferLines.Any(l => l.AssetOperationId == o.Id && l.AssetId == assetId)
                || context.AssetDisposalLines.Any(l => l.AssetOperationId == o.Id && l.AssetId == assetId)
                || context.AssetRevaluationLines.Any(l => l.AssetOperationId == o.Id && l.AssetId == assetId)
                || context.AssetImpairmentLines.Any(l => l.AssetOperationId == o.Id && l.AssetId == assetId)
                || context.AssetDepreciationLines.Any(l => l.AssetOperationId == o.Id && l.AssetId == assetId)
                || context.AssetCostAdditions.Any(h => h.AssetOperationId == o.Id && h.AssetId == assetId)
                || context.AssetCountLines.Any(l => l.AssetOperationId == o.Id && l.AssetId == assetId));
        }

        if (request.AssetGroupId is { } assetGroupId)
        {
            query = query.Where(o =>
                context.AssetRegistrationLines.Any(l => l.AssetOperationId == o.Id
                    && context.Assets.Any(a => a.Id == l.AssetId && a.AssetGroupId == assetGroupId))
                || context.AssetTransferLines.Any(l => l.AssetOperationId == o.Id
                    && context.Assets.Any(a => a.Id == l.AssetId && a.AssetGroupId == assetGroupId))
                || context.AssetDisposalLines.Any(l => l.AssetOperationId == o.Id
                    && context.Assets.Any(a => a.Id == l.AssetId && a.AssetGroupId == assetGroupId))
                || context.AssetRevaluationLines.Any(l => l.AssetOperationId == o.Id
                    && context.Assets.Any(a => a.Id == l.AssetId && a.AssetGroupId == assetGroupId))
                || context.AssetImpairmentLines.Any(l => l.AssetOperationId == o.Id
                    && context.Assets.Any(a => a.Id == l.AssetId && a.AssetGroupId == assetGroupId))
                || context.AssetDepreciationLines.Any(l => l.AssetOperationId == o.Id
                    && context.Assets.Any(a => a.Id == l.AssetId && a.AssetGroupId == assetGroupId))
                || context.AssetCountLines.Any(l => l.AssetOperationId == o.Id
                    && context.Assets.Any(a => a.Id == l.AssetId && a.AssetGroupId == assetGroupId))
                || context.AssetCostAdditions.Any(h => h.AssetOperationId == o.Id
                    && context.Assets.Any(a => a.Id == h.AssetId && a.AssetGroupId == assetGroupId)));
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var operations = await query
            .OrderByDescending(o => o.OperationDate)
            .ThenByDescending(o => o.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        if (operations.Count == 0)
            return new PaginatedList<AssetOperationListResponse>([], totalCount, page, pageSize);

        var operationIds = operations.Select(o => o.Id).ToList();
        var creatorIds = operations
            .Select(o => int.TryParse(o.CreatedBy, out var id) ? (int?)id : null)
            .Where(id => id.HasValue)
            .Select(id => id!.Value)
            .Distinct()
            .ToList();

        var approveIds = operations
            .Where(o => o.ApprovedById.HasValue)
            .Select(o => o.ApprovedById!.Value)
            .Distinct()
            .ToList();

        var userIds = creatorIds.Concat(approveIds).Distinct().ToList();

        var users = await context.Users
            .AsNoTracking()
            .Where(u => userIds.Contains(u.Id))
            .Select(u => new UserLookup(u.Id, u.Login, u.DepartmentId))
            .ToDictionaryAsync(u => u.Id, cancellationToken);

        var unitIds = users.Values
            .Where(u => u.DepartmentId.HasValue)
            .Select(u => u.DepartmentId!.Value)
            .Distinct()
            .ToList();

        var units = await context.OrganizationalUnits
            .AsNoTracking()
            .Where(u => unitIds.Contains(u.Id))
            .Select(u => new { u.Id, u.Name })
            .ToDictionaryAsync(u => u.Id, u => u.Name, cancellationToken);

        var reversalOriginalIds = await context.AssetOperations
            .AsNoTracking()
            .Where(o => o.ReversalOfOperationId != null
                && operationIds.Contains(o.ReversalOfOperationId.Value))
            .Select(o => o.ReversalOfOperationId!.Value)
            .Distinct()
            .ToListAsync(cancellationToken);

        var reversals = reversalOriginalIds.ToHashSet();

        var items = new List<AssetOperationListResponse>(operations.Count);
        foreach (var operation in operations)
        {
            var creatorId = int.TryParse(operation.CreatedBy, out var parsedCreator) ? parsedCreator : (int?)null;
            users.TryGetValue(creatorId ?? 0, out var creator);
            var unitId = creator?.DepartmentId;
            var unitName = unitId.HasValue && units.TryGetValue(unitId.Value, out var name) ? name : null;

            UserLookup? approver = null;
            if (operation.ApprovedById is int approvedUserId)
                users.TryGetValue(approvedUserId, out approver);

            items.Add(new AssetOperationListResponse(
                operation.Id,
                operation.OperationNumber,
                operation.OperationType,
                operation.Status,
                operation.OperationDate,
                operation.FiscalPeriodId,
                creatorId,
                creator?.Login,
                operation.ApprovedById,
                approver?.Login,
                unitId,
                unitName,
                await CountLinesAsync(operation.Id, cancellationToken),
                reversals.Contains(operation.Id),
                operation.LastModified));
        }

        return new PaginatedList<AssetOperationListResponse>(items, totalCount, page, pageSize);
    }

    private sealed record UserLookup(int Id, string Login, int? DepartmentId);

    private async Task<int> CountLinesAsync(int assetOperationId, CancellationToken cancellationToken) =>
        await context.AssetReceiptLines.CountAsync(l => l.AssetOperationId == assetOperationId, cancellationToken)
        + await context.AssetRegistrationLines.CountAsync(l => l.AssetOperationId == assetOperationId, cancellationToken)
        + await context.AssetTransferLines.CountAsync(l => l.AssetOperationId == assetOperationId, cancellationToken)
        + await context.AssetDisposalLines.CountAsync(l => l.AssetOperationId == assetOperationId, cancellationToken)
        + await context.AssetRevaluationLines.CountAsync(l => l.AssetOperationId == assetOperationId, cancellationToken)
        + await context.AssetImpairmentLines.CountAsync(l => l.AssetOperationId == assetOperationId, cancellationToken)
        + await context.AssetDepreciationLines.CountAsync(l => l.AssetOperationId == assetOperationId, cancellationToken)
        + await context.AssetCountLines.CountAsync(l => l.AssetOperationId == assetOperationId, cancellationToken)
        // إضافة التكلفة (DEP-043): الرأس هو السطر الوحيد في المستند.
        + await context.AssetCostAdditions.CountAsync(h => h.AssetOperationId == assetOperationId, cancellationToken);
}
