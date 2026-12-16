using ERP_Government.Application.Assets.Operations.Common;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Security.Enums;

namespace ERP_Government.Application.Assets.Operations.Queries.GetReviewQueue;

/// <summary>
/// The shared review queue (FR-014, contracts §2.2): every submitted operation whose
/// type the caller may approve, oldest submission first.
/// </summary>
/// <remarks>
/// The route is gated by <c>AssetOperations.View</c>; row visibility additionally
/// requires <c>{row.OperationType}.Approve</c> resolved through the shared access
/// filter, which fails closed. Submission time is the latest recorded
/// <c>ApprovalHistory</c> submit decision, not a column on the operation.
/// </remarks>
[Authorize(Policy = PermissionCodes.AssetOperationsView)]
public record GetReviewQueueQuery(
    AssetOperationType? Type = null,
    AssetOperationStatus? Status = AssetOperationStatus.Submitted,
    DateOnly? FromDate = null,
    DateOnly? ToDate = null,
    int? CreatedById = null,
    int? OrganizationalUnitId = null,
    int Page = 1,
    int PageSize = 20) : IRequest<PaginatedList<ReviewQueueItemResponse>>;

public record ReviewQueueItemResponse(
    int AssetOperationId,
    string OperationNumber,
    AssetOperationType OperationType,
    AssetOperationStatus Status,
    DateOnly OperationDate,
    int? CreatedByUserId,
    string? CreatedByName,
    DateTimeOffset? SubmittedAt,
    int? OrganizationalUnitId,
    string? OrganizationalUnitName,
    int LineCount);

public class GetReviewQueueQueryHandler(
    IApplicationDbContext context,
    AssetOperationAccessFilter accessFilter)
    : IRequestHandler<GetReviewQueueQuery, PaginatedList<ReviewQueueItemResponse>>
{
    public async Task<PaginatedList<ReviewQueueItemResponse>> Handle(
        GetReviewQueueQuery request,
        CancellationToken cancellationToken)
    {
        var page = Math.Max(request.Page, 1);
        var pageSize = Math.Clamp(request.PageSize, 1, 100);

        var allowedTypes = await accessFilter.AllowedTypesAsync(AssetOperationAction.Approve);
        if (allowedTypes.Count == 0)
            return new PaginatedList<ReviewQueueItemResponse>([], 0, page, pageSize);

        var submission =
            from history in context.ApprovalHistory
            where history.DocumentType == AssetOperationHistory.DocumentType
                && history.Action == ApprovalAction.Submit
            group history by history.DocumentId into submitted
            select new
            {
                AssetOperationId = submitted.Key,
                SubmittedAt = submitted.Max(h => (DateTimeOffset?)h.DecisionAt)
            };

        var query =
            from operation in context.AssetOperations.AsNoTracking()
            join submitted in submission on operation.Id equals submitted.AssetOperationId
            where allowedTypes.Contains(operation.OperationType)
            select new { operation, submitted.SubmittedAt };

        if (request.Type is { } type)
            query = query.Where(x => x.operation.OperationType == type);

        if (request.Status is { } status)
            query = query.Where(x => x.operation.Status == status);

        if (request.FromDate is { } fromDate)
            query = query.Where(x => x.operation.OperationDate >= fromDate);

        if (request.ToDate is { } toDate)
            query = query.Where(x => x.operation.OperationDate <= toDate);

        if (request.CreatedById is { } createdById)
        {
            var creator = createdById.ToString();
            query = query.Where(x => x.operation.CreatedBy == creator);
        }

        if (request.OrganizationalUnitId is { } organizationalUnitId)
        {
            query = query.Where(x => context.Users.Any(u =>
                u.DepartmentId == organizationalUnitId && u.Id.ToString() == x.operation.CreatedBy));
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var rows = await query
            .OrderBy(x => x.SubmittedAt)
            .ThenBy(x => x.operation.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        if (rows.Count == 0)
            return new PaginatedList<ReviewQueueItemResponse>([], totalCount, page, pageSize);

        var creatorIds = rows
            .Select(x => int.TryParse(x.operation.CreatedBy, out var id) ? (int?)id : null)
            .Where(id => id.HasValue)
            .Select(id => id!.Value)
            .Distinct()
            .ToList();

        var users = await context.Users
            .AsNoTracking()
            .Where(u => creatorIds.Contains(u.Id))
            .Select(u => new { u.Id, u.Login, u.DepartmentId })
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

        var items = new List<ReviewQueueItemResponse>(rows.Count);
        foreach (var row in rows)
        {
            var creatorId = int.TryParse(row.operation.CreatedBy, out var parsed) ? parsed : (int?)null;
            users.TryGetValue(creatorId ?? 0, out var creator);
            var unitId = creator?.DepartmentId;
            var unitName = unitId.HasValue && units.TryGetValue(unitId.Value, out var name) ? name : null;

            items.Add(new ReviewQueueItemResponse(
                row.operation.Id,
                row.operation.OperationNumber,
                row.operation.OperationType,
                row.operation.Status,
                row.operation.OperationDate,
                creatorId,
                creator?.Login,
                row.SubmittedAt,
                unitId,
                unitName,
                await CountLinesAsync(row.operation.Id, cancellationToken)));
        }

        return new PaginatedList<ReviewQueueItemResponse>(items, totalCount, page, pageSize);
    }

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
