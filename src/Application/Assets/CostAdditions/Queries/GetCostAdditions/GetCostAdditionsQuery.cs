using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;

namespace ERP_Government.Application.Assets.CostAdditions.Queries.GetCostAdditions;

/// <summary>
/// DEP-043: the cost-addition documents list — paged, filterable by status, asset,
/// currency, date range, and document/operation number.
/// </summary>
[Authorize(Policy = PermissionCodes.AssetCostAdditionsView)]
public record GetCostAdditionsQuery(
    string? Search = null,
    string? Status = null,
    int? AssetId = null,
    int? CurrencyId = null,
    DateOnly? FromDate = null,
    DateOnly? ToDate = null,
    int Page = 1,
    int PageSize = 20) : IRequest<PaginatedList<CostAdditionListResponse>>;

public record CostAdditionListResponse(
    int AssetOperationId,
    string OperationNumber,
    AssetOperationStatus Status,
    DateOnly OperationDate,
    int AssetId,
    string AssetCode,
    string AssetName,
    decimal Amount,
    int CurrencyId,
    string CurrencyName,
    decimal? AmountBase,
    int CounterAccountId,
    string CounterAccountName,
    string? DocumentNumber,
    DateOnly? DocumentDate);

public class GetCostAdditionsQueryHandler(
    IApplicationDbContext context) : IRequestHandler<GetCostAdditionsQuery, PaginatedList<CostAdditionListResponse>>
{
    public async Task<PaginatedList<CostAdditionListResponse>> Handle(
        GetCostAdditionsQuery request, CancellationToken cancellationToken)
    {
        IQueryable<AssetCostAddition> query = context.AssetCostAdditions;

        if (!string.IsNullOrWhiteSpace(request.Status)
            && Enum.TryParse<AssetOperationStatus>(request.Status, ignoreCase: true, out var status))
        {
            query = query.Where(h =>
                context.AssetOperations.Any(o => o.Id == h.AssetOperationId && o.Status == status));
        }

        if (request.AssetId is { } assetId)
            query = query.Where(h => h.AssetId == assetId);

        if (request.CurrencyId is { } currencyId)
            query = query.Where(h => h.CurrencyId == currencyId);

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
                (h.DocumentNumber != null && h.DocumentNumber.ToLower().Contains(search))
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
            return new PaginatedList<CostAdditionListResponse>([], totalCount, request.Page, request.PageSize);

        var operationIds = headers.Select(h => h.AssetOperationId).ToList();
        var assetIds = headers.Select(h => h.AssetId).Distinct().ToList();
        var currencyIds = headers.Select(h => h.CurrencyId).Distinct().ToList();
        var accountIds = headers.Select(h => h.CounterAccountId).Distinct().ToList();

        var operations = await context.AssetOperations
            .Where(o => operationIds.Contains(o.Id))
            .ToDictionaryAsync(o => o.Id, cancellationToken);
        var assets = await context.Assets
            .Where(a => assetIds.Contains(a.Id))
            .ToDictionaryAsync(a => a.Id, cancellationToken);
        var currencies = await context.Currencies
            .Where(c => currencyIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, cancellationToken);
        var accounts = await context.Accounts
            .Where(a => accountIds.Contains(a.Id))
            .ToDictionaryAsync(a => a.Id, cancellationToken);

        var items = headers
            .Where(h => operations.ContainsKey(h.AssetOperationId) && assets.ContainsKey(h.AssetId))
            .Select(h =>
            {
                var operation = operations[h.AssetOperationId];
                var asset = assets[h.AssetId];
                currencies.TryGetValue(h.CurrencyId, out var currency);
                accounts.TryGetValue(h.CounterAccountId, out var account);
                return new CostAdditionListResponse(
                    h.AssetOperationId,
                    operation.OperationNumber,
                    operation.Status,
                    operation.OperationDate,
                    h.AssetId,
                    asset.Code,
                    asset.Name,
                    h.Amount,
                    h.CurrencyId,
                    currency?.Name ?? string.Empty,
                    h.AmountBase,
                    h.CounterAccountId,
                    account?.Name ?? string.Empty,
                    h.DocumentNumber,
                    h.DocumentDate);
            })
            .ToList();

        return new PaginatedList<CostAdditionListResponse>(
            items, totalCount, request.Page, request.PageSize);
    }
}
