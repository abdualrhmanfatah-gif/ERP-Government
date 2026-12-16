using ERP_Government.Application.Inventory.Items.Enums;
using ERP_Government.Domain.Inventory.Entities;
using ERP_Government.Application.Common.Security;

namespace ERP_Government.Application.Inventory.Items.Queries.GetItems;

[Authorize(Policy = PermissionCodes.ItemsView)]
public record GetItemsQuery(
    string? Search = null,
    int? CategoryId = null,
    int? UnitId = null,
    ItemType? ItemType = null,
    bool? IsActive = null,
    bool? UnderReorderLevel = null,
    int Page = 1,
    int PageSize = 20) : IRequest<PaginatedList<Item>>;

public class GetItemsQueryHandler(
    IApplicationDbContext context) : IRequestHandler<GetItemsQuery, PaginatedList<Item>>
{
    public async Task<PaginatedList<Item>> Handle(
        GetItemsQuery request,
        CancellationToken cancellationToken)
    {
        IQueryable<Item> query = context.Items
            .Include(i => i.Category)
            .Include(i => i.Unit);

        if (request.CategoryId.HasValue)
            query = query.Where(i => i.CategoryId == request.CategoryId.Value);

        if (request.UnitId.HasValue)
            query = query.Where(i => i.UnitId == request.UnitId.Value);

        if (request.ItemType.HasValue)
        {
            var typeName = request.ItemType.Value.ToString();
            query = query.Where(i => i.ItemType == typeName);
        }

        if (request.IsActive.HasValue)
            query = query.Where(i => i.IsActive == request.IsActive.Value);

        if (request.UnderReorderLevel == true)
            query = query.Where(i => i.AvailableQuantity.HasValue && i.ReorderLevel.HasValue && i.AvailableQuantity <= i.ReorderLevel);

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var search = request.Search.Trim().ToLower();
            query = query.Where(i =>
                i.Code.ToLower().Contains(search) ||
                i.Name.ToLower().Contains(search) ||
                (i.Barcode != null && i.Barcode.ToLower().Contains(search)));
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderBy(i => i.Code)
            .Skip((request.Page - 1) * request.PageSize)
            .Take(request.PageSize)
            .ToListAsync(cancellationToken);

        // Reflect purchased/received stock in the item's available quantity.
        // AvailableQuantity on Item is not maintained by stock movements, so it is
        // derived here from OpeningStock + non-reversed StockTransactions.
        var itemIds = items.Select(i => i.Id).ToList();
        if (itemIds.Count > 0)
        {
            var stockSums = await context.StockTransactions
                .Where(t => itemIds.Contains(t.ItemId) && !t.IsReversed)
                .GroupBy(t => t.ItemId)
                .Select(g => new { ItemId = g.Key, Qty = g.Sum(t => t.Quantity * (t.ConversionFactor ?? 1m)) })
                .ToListAsync(cancellationToken);
            var sumsById = stockSums.ToDictionary(x => x.ItemId, x => x.Qty);

            foreach (var item in items)
            {
                var received = sumsById.TryGetValue(item.Id, out var qty) ? qty : 0m;
                item.AvailableQuantity = (item.OpeningStock ?? 0m) + received - (item.ReservedQuantity ?? 0m);
            }
        }

        return new PaginatedList<Item>(items, totalCount, request.Page, request.PageSize);
    }
}
