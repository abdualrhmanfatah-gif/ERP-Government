using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;

namespace ERP_Government.Application.Assets.Disposals.Queries.GetDisposals;

/// <summary>
/// The disposal documents list (contracts §12): paged, filterable by status,
/// date range, and operation or decision number, permission-gated by
/// <c>AssetDisposals.View</c>.
/// </summary>
[Authorize(Policy = PermissionCodes.AssetDisposalsView)]
public record GetDisposalsQuery(
    string? Search = null,
    string? Status = null,
    DateOnly? FromDate = null,
    DateOnly? ToDate = null,
    int Page = 1,
    int PageSize = 20) : IRequest<PaginatedList<DisposalListResponse>>;

public record DisposalListResponse(
    int AssetOperationId,
    string OperationNumber,
    AssetOperationStatus Status,
    DateOnly OperationDate,
    string DecisionReference,
    int LineCount,
    decimal TotalGainOrLoss,
    string? Reason);

public class GetDisposalsQueryHandler(
    IApplicationDbContext context) : IRequestHandler<GetDisposalsQuery, PaginatedList<DisposalListResponse>>
{
    public async Task<PaginatedList<DisposalListResponse>> Handle(
        GetDisposalsQuery request, CancellationToken cancellationToken)
    {
        IQueryable<AssetDisposal> query = context.AssetDisposals;

        if (!string.IsNullOrWhiteSpace(request.Status)
            && Enum.TryParse<AssetOperationStatus>(request.Status, ignoreCase: true, out var status))
        {
            query = query.Where(h =>
                context.AssetOperations.Any(o => o.Id == h.AssetOperationId && o.Status == status));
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
                h.DecisionReference.ToLower().Contains(search)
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
            return new PaginatedList<DisposalListResponse>([], totalCount, request.Page, request.PageSize);

        var operationIds = headers.Select(h => h.AssetOperationId).ToList();
        var operations = await context.AssetOperations
            .Where(o => operationIds.Contains(o.Id))
            .ToDictionaryAsync(o => o.Id, cancellationToken);
        var lineTotals = await context.AssetDisposalLines
            .Where(l => operationIds.Contains(l.AssetOperationId))
            .GroupBy(l => l.AssetOperationId)
            .Select(g => new
            {
                AssetOperationId = g.Key,
                LineCount = g.Count(),
                TotalGainOrLoss = g.Sum(l => l.GainOrLoss)
            })
            .ToDictionaryAsync(x => x.AssetOperationId, cancellationToken);

        var items = headers
            .Where(h => operations.ContainsKey(h.AssetOperationId))
            .Select(h =>
            {
                var operation = operations[h.AssetOperationId];
                lineTotals.TryGetValue(h.AssetOperationId, out var totals);
                return new DisposalListResponse(
                    h.AssetOperationId,
                    operation.OperationNumber,
                    operation.Status,
                    operation.OperationDate,
                    h.DecisionReference,
                    totals?.LineCount ?? 0,
                    totals?.TotalGainOrLoss ?? 0m,
                    operation.Reason);
            })
            .ToList();

        return new PaginatedList<DisposalListResponse>(
            items, totalCount, request.Page, request.PageSize);
    }
}
