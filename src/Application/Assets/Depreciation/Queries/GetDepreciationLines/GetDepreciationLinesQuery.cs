using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Enums;

namespace ERP_Government.Application.Assets.Depreciation.Queries.GetDepreciationLines;

/// <summary>
/// The paged lines of one depreciation run (FR-078, FR-115): every line is the
/// frozen snapshot of the batch that produced it (FR-082).
/// </summary>
[Authorize(Policy = PermissionCodes.AssetDepreciationView)]
public record GetDepreciationLinesQuery(
    int AssetOperationId,
    int Page = 1,
    int PageSize = 50) : IRequest<Result<PaginatedList<DepreciationLineResponse>>>;

public record DepreciationLineResponse(
    int LineNumber,
    int AssetId,
    string AssetCode,
    string AssetName,
    AssetDepreciationMethod Method,
    DateOnly CalculationFrom,
    DateOnly CalculationTo,
    decimal CarryingAmountBefore,
    decimal AccumulatedDepreciationBefore,
    decimal ResidualValue,
    decimal? RemainingLifeMonths,
    decimal? DepreciationRate,
    decimal? UnitsUsed,
    decimal? RemainingUnitsBefore,
    AssetProrationConvention ProrationConvention,
    decimal Amount,
    string? Notes);

public class GetDepreciationLinesQueryHandler(
    IApplicationDbContext context) : IRequestHandler<GetDepreciationLinesQuery, Result<PaginatedList<DepreciationLineResponse>>>
{
    public async Task<Result<PaginatedList<DepreciationLineResponse>>> Handle(
        GetDepreciationLinesQuery request, CancellationToken cancellationToken)
    {
        var operationExists = await context.AssetOperations
            .AnyAsync(o => o.Id == request.AssetOperationId
                && o.OperationType == AssetOperationType.Depreciation, cancellationToken);
        if (!operationExists)
            return Result<PaginatedList<DepreciationLineResponse>>.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.NotFound,
                "لا توجد دفعة إهلاك بالرقم المطلوب.");

        var query = context.AssetDepreciationLines
            .Where(l => l.AssetOperationId == request.AssetOperationId);

        var totalCount = await query.CountAsync(cancellationToken);

        var lines = await query
            .Include(l => l.Asset)
            .OrderBy(l => l.LineNumber)
            .Skip((request.Page - 1) * request.PageSize)
            .Take(request.PageSize)
            .ToListAsync(cancellationToken);

        var items = lines
            .Select(l => new DepreciationLineResponse(
                LineNumber: l.LineNumber,
                AssetId: l.AssetId,
                AssetCode: l.Asset?.Code ?? string.Empty,
                AssetName: l.Asset?.Name ?? string.Empty,
                Method: l.Method,
                CalculationFrom: l.CalculationFrom,
                CalculationTo: l.CalculationTo,
                CarryingAmountBefore: l.CarryingAmountBefore,
                AccumulatedDepreciationBefore: l.AccumulatedDepreciationBefore,
                ResidualValue: l.ResidualValue,
                RemainingLifeMonths: l.RemainingLifeMonths,
                DepreciationRate: l.DepreciationRate,
                UnitsUsed: l.UnitsUsed,
                RemainingUnitsBefore: l.RemainingUnitsBefore,
                ProrationConvention: l.ProrationConvention,
                Amount: l.Amount,
                Notes: l.Notes))
            .ToList();

        return Result<PaginatedList<DepreciationLineResponse>>.Success(
            new PaginatedList<DepreciationLineResponse>(items, totalCount, request.Page, request.PageSize));
    }
}
