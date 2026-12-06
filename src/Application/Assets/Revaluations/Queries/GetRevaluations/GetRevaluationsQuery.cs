using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;

namespace ERP_Government.Application.Assets.Revaluations.Queries.GetRevaluations;

/// <summary>
/// The revaluation documents list (contracts §12): paged, filterable by status,
/// date range, group, and operation/report number, permission-gated by
/// <c>AssetRevaluations.View</c>.
/// </summary>
[Authorize(Policy = PermissionCodes.AssetRevaluationsView)]
public record GetRevaluationsQuery(
    string? Search = null,
    string? Status = null,
    int? AssetGroupId = null,
    DateOnly? FromDate = null,
    DateOnly? ToDate = null,
    int Page = 1,
    int PageSize = 20) : IRequest<PaginatedList<RevaluationListResponse>>;

public record RevaluationListResponse(
    int AssetOperationId,
    string OperationNumber,
    AssetOperationStatus Status,
    DateOnly OperationDate,
    int AssetGroupId,
    string GroupCode,
    string GroupName,
    AssetRevaluationMeasurementBasis MeasurementBasis,
    string AppraiserName,
    string ReportNumber,
    DateOnly ReportDate,
    int LineCount,
    decimal TotalRevaluationAmount);

public class GetRevaluationsQueryHandler(
    IApplicationDbContext context) : IRequestHandler<GetRevaluationsQuery, PaginatedList<RevaluationListResponse>>
{
    public async Task<PaginatedList<RevaluationListResponse>> Handle(
        GetRevaluationsQuery request, CancellationToken cancellationToken)
    {
        IQueryable<AssetRevaluation> query = context.AssetRevaluations;

        if (!string.IsNullOrWhiteSpace(request.Status)
            && Enum.TryParse<AssetOperationStatus>(request.Status, ignoreCase: true, out var status))
        {
            query = query.Where(h =>
                context.AssetOperations.Any(o => o.Id == h.AssetOperationId && o.Status == status));
        }

        if (request.AssetGroupId is { } groupId)
            query = query.Where(h => h.AssetGroupId == groupId);

        if (request.FromDate.HasValue)
            query = query.Where(h =>
                context.AssetOperations.Any(o => o.Id == h.AssetOperationId
                    && o.OperationDate >= request.FromDate.Value));

        if (request.ToDate.HasValue)
            query = query.Where(h =>
                context.AssetOperations.Any(o => o.Id == h.AssetOperationId
                    && o.OperationDate <= request.ToDate.Value));

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var search = request.Search.Trim().ToLower();
            query = query.Where(h =>
                h.ReportNumber.ToLower().Contains(search)
                || context.AssetOperations.Any(o => o.Id == h.AssetOperationId
                    && o.OperationNumber.ToLower().Contains(search)));
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var headers = await query
            .OrderByDescending(h => h.AssetOperationId)
            .Skip((request.Page - 1) * request.PageSize)
            .Take(request.PageSize)
            .ToListAsync(cancellationToken);

        if (headers.Count == 0)
            return new PaginatedList<RevaluationListResponse>([], totalCount, request.Page, request.PageSize);

        var operationIds = headers.Select(h => h.AssetOperationId).ToList();
        var operations = await context.AssetOperations
            .Where(o => operationIds.Contains(o.Id))
            .ToDictionaryAsync(o => o.Id, cancellationToken);
        var groups = await context.AssetGroups
            .Where(g => headers.Select(h => h.AssetGroupId).Contains(g.Id))
            .ToDictionaryAsync(g => g.Id, cancellationToken);
        var lineTotals = await context.AssetRevaluationLines
            .Where(l => operationIds.Contains(l.AssetOperationId))
            .GroupBy(l => l.AssetOperationId)
            .Select(g => new
            {
                AssetOperationId = g.Key,
                LineCount = g.Count(),
                TotalRevaluationAmount = g.Sum(l => l.RevaluationAmount)
            })
            .ToDictionaryAsync(x => x.AssetOperationId, cancellationToken);

        var items = headers
            .Where(h => operations.ContainsKey(h.AssetOperationId) && groups.ContainsKey(h.AssetGroupId))
            .Select(h =>
            {
                var operation = operations[h.AssetOperationId];
                var group = groups[h.AssetGroupId];
                lineTotals.TryGetValue(h.AssetOperationId, out var totals);
                return new RevaluationListResponse(
                    h.AssetOperationId,
                    operation.OperationNumber,
                    operation.Status,
                    operation.OperationDate,
                    h.AssetGroupId,
                    group.Code,
                    group.Name,
                    h.MeasurementBasis,
                    h.AppraiserName,
                    h.ReportNumber,
                    h.ReportDate,
                    totals?.LineCount ?? 0,
                    totals?.TotalRevaluationAmount ?? 0m);
            })
            .ToList();

        return new PaginatedList<RevaluationListResponse>(
            items, totalCount, request.Page, request.PageSize);
    }
}
