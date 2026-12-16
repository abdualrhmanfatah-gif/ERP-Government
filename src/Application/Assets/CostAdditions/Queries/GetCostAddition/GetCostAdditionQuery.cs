using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Enums;

namespace ERP_Government.Application.Assets.CostAdditions.Queries.GetCostAddition;

/// <summary>
/// DEP-043: one cost-addition document. The header is the whole document, so the
/// detail is a single record with the asset, currency, counter account, and the frozen
/// base amount once execution has fixed it.
/// </summary>
[Authorize(Policy = PermissionCodes.AssetCostAdditionsView)]
public record GetCostAdditionQuery(int AssetOperationId) : IRequest<Result<CostAdditionDetailResponse>>;

public record CostAdditionDetailResponse(
    int AssetOperationId,
    string OperationNumber,
    AssetOperationStatus Status,
    DateOnly OperationDate,
    int AssetId,
    string AssetCode,
    string AssetName,
    int AssetGroupId,
    string AssetGroupName,
    decimal Amount,
    int CurrencyId,
    string CurrencyCode,
    string CurrencyName,
    decimal? ExchangeRate,
    DateOnly? ExchangeRateDate,
    decimal? AmountBase,
    int CounterAccountId,
    string CounterAccountCode,
    string CounterAccountName,
    string? DocumentNumber,
    DateOnly? DocumentDate,
    string? Notes,
    byte[] RowVersion);

public class GetCostAdditionQueryHandler(
    IApplicationDbContext context) : IRequestHandler<GetCostAdditionQuery, Result<CostAdditionDetailResponse>>
{
    public async Task<Result<CostAdditionDetailResponse>> Handle(
        GetCostAdditionQuery request, CancellationToken cancellationToken)
    {
        var header = await context.AssetCostAdditions
            .FirstOrDefaultAsync(h => h.AssetOperationId == request.AssetOperationId, cancellationToken);

        if (header is null)
            return Result<CostAdditionDetailResponse>.Failure(
                ErrorCodes.Assets.CostAdditionNotFound, ErrorCategory.NotFound,
                "مستند إضافة التكلفة غير موجود.");

        var operation = await context.AssetOperations
            .FirstOrDefaultAsync(o => o.Id == header.AssetOperationId, cancellationToken);

        if (operation is null)
            return Result<CostAdditionDetailResponse>.Failure(
                ErrorCodes.Assets.CostAdditionNotFound, ErrorCategory.NotFound,
                "عملية إضافة التكلفة غير موجودة.");

        var asset = await context.Assets
            .FirstOrDefaultAsync(a => a.Id == header.AssetId, cancellationToken);

        var group = asset is null
            ? null
            : await context.AssetGroups
                .FirstOrDefaultAsync(g => g.Id == asset.AssetGroupId, cancellationToken);

        var currency = await context.Currencies
            .FirstOrDefaultAsync(c => c.Id == header.CurrencyId, cancellationToken);

        var account = await context.Accounts
            .FirstOrDefaultAsync(a => a.Id == header.CounterAccountId, cancellationToken);

        var detail = new CostAdditionDetailResponse(
            header.AssetOperationId,
            operation.OperationNumber,
            operation.Status,
            operation.OperationDate,
            header.AssetId,
            asset?.Code ?? string.Empty,
            asset?.Name ?? string.Empty,
            asset?.AssetGroupId ?? 0,
            group?.Name ?? string.Empty,
            header.Amount,
            header.CurrencyId,
            currency?.Code ?? string.Empty,
            currency?.Name ?? string.Empty,
            header.ExchangeRate,
            header.ExchangeRateDate,
            header.AmountBase,
            header.CounterAccountId,
            account?.Code ?? string.Empty,
            account?.Name ?? string.Empty,
            header.DocumentNumber,
            header.DocumentDate,
            header.Notes ?? operation.Notes,
            operation.RowVersion);

        return Result<CostAdditionDetailResponse>.Success(detail);
    }
}
