using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;

namespace ERP_Government.Application.Assets.Impairments.Queries.GetImpairments;

/// <summary>
/// The impairment documents list (contracts §12): paged, filterable by status,
/// action, date range, and operation/report number, permission-gated by
/// <c>AssetImpairments.View</c>.
/// </summary>
[Authorize(Policy = PermissionCodes.AssetImpairmentsView)]
public record GetImpairmentsQuery(
    string? Search = null,
    string? Status = null,
    string? Action = null,
    DateOnly? FromDate = null,
    DateOnly? ToDate = null,
    int Page = 1,
    int PageSize = 20) : IRequest<PaginatedList<ImpairmentListResponse>>;

public record ImpairmentListResponse(
    int AssetOperationId,
    string OperationNumber,
    AssetOperationStatus Status,
    DateOnly OperationDate,
    AssetImpairmentAction ImpairmentAction,
    AssetImpairmentAssessmentBasis AssessmentBasis,
    string AssessorName,
    string ReportNumber,
    DateOnly ReportDate,
    int LineCount,
    decimal TotalAmount);

public class GetImpairmentsQueryHandler(
    IApplicationDbContext context) : IRequestHandler<GetImpairmentsQuery, PaginatedList<ImpairmentListResponse>>
{
    public async Task<PaginatedList<ImpairmentListResponse>> Handle(
        GetImpairmentsQuery request, CancellationToken cancellationToken)
    {
        IQueryable<AssetImpairment> query = context.AssetImpairments;

        if (!string.IsNullOrWhiteSpace(request.Status)
            && Enum.TryParse<AssetOperationStatus>(request.Status, ignoreCase: true, out var status))
        {
            query = query.Where(h =>
                context.AssetOperations.Any(o => o.Id == h.AssetOperationId && o.Status == status));
        }

        if (!string.IsNullOrWhiteSpace(request.Action)
            && Enum.TryParse<AssetImpairmentAction>(request.Action, ignoreCase: true, out var action))
        {
            query = query.Where(h => h.ImpairmentAction == action);
        }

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
            return new PaginatedList<ImpairmentListResponse>([], totalCount, request.Page, request.PageSize);

        var operationIds = headers.Select(h => h.AssetOperationId).ToList();
        var operations = await context.AssetOperations
            .Where(o => operationIds.Contains(o.Id))
            .ToDictionaryAsync(o => o.Id, cancellationToken);
        var lineTotals = await context.AssetImpairmentLines
            .Where(l => operationIds.Contains(l.AssetOperationId))
            .GroupBy(l => l.AssetOperationId)
            .Select(g => new
            {
                AssetOperationId = g.Key,
                LineCount = g.Count(),
                TotalAmount = g.Sum(l => l.Amount)
            })
            .ToDictionaryAsync(x => x.AssetOperationId, cancellationToken);

        var items = headers
            .Where(h => operations.ContainsKey(h.AssetOperationId))
            .Select(h =>
            {
                var operation = operations[h.AssetOperationId];
                lineTotals.TryGetValue(h.AssetOperationId, out var totals);
                return new ImpairmentListResponse(
                    h.AssetOperationId,
                    operation.OperationNumber,
                    operation.Status,
                    operation.OperationDate,
                    h.ImpairmentAction,
                    h.AssessmentBasis,
                    h.AssessorName,
                    h.ReportNumber,
                    h.ReportDate,
                    totals?.LineCount ?? 0,
                    totals?.TotalAmount ?? 0m);
            })
            .ToList();

        return new PaginatedList<ImpairmentListResponse>(
            items, totalCount, request.Page, request.PageSize);
    }
}
