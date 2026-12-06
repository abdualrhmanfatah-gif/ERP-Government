using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Enums;

namespace ERP_Government.Application.Assets.Depreciation.Queries.GetDepreciationRun;

/// <summary>
/// One depreciation run with its header and how far its batches have progressed
/// (FR-077, FR-117). The header's key is the operation id, so number, status,
/// and period arrive in one read.
/// </summary>
[Authorize(Policy = PermissionCodes.AssetDepreciationView)]
public record GetDepreciationRunQuery(int AssetOperationId) : IRequest<Result<DepreciationRunResponse>>;

public record DepreciationRunResponse(
    int AssetOperationId,
    string OperationNumber,
    AssetOperationStatus Status,
    DateOnly OperationDate,
    int? FiscalPeriodId,
    DateOnly PeriodFrom,
    DateOnly PeriodTo,
    MissedPeriodsPolicy? MissedPeriodsPolicy,
    int ProcessedAssetCount,
    int LineCount,
    decimal TotalAmount,
    byte[] RowVersion);

public class GetDepreciationRunQueryHandler(
    IApplicationDbContext context) : IRequestHandler<GetDepreciationRunQuery, Result<DepreciationRunResponse>>
{
    public async Task<Result<DepreciationRunResponse>> Handle(
        GetDepreciationRunQuery request, CancellationToken cancellationToken)
    {
        var header = await context.AssetDepreciationRuns
            .FirstOrDefaultAsync(h => h.AssetOperationId == request.AssetOperationId, cancellationToken);

        if (header is null)
            return Result<DepreciationRunResponse>.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.NotFound,
                "لا توجد دفعة إهلاك بالرقم المطلوب.");

        var operation = await context.AssetOperations
            .FirstOrDefaultAsync(o => o.Id == header.AssetOperationId, cancellationToken);

        if (operation is null)
            return Result<DepreciationRunResponse>.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.NotFound,
                "عملية دفعة الإهلاك غير موجودة.");

        var lines = context.AssetDepreciationLines
            .Where(l => l.AssetOperationId == header.AssetOperationId);

        var lineCount = await lines.CountAsync(cancellationToken);
        var processedAssetCount = await lines.Select(l => l.AssetId).Distinct().CountAsync(cancellationToken);
        var totalAmount = await lines.SumAsync(l => l.Amount, cancellationToken);

        return Result<DepreciationRunResponse>.Success(new DepreciationRunResponse(
            AssetOperationId: operation.Id,
            OperationNumber: operation.OperationNumber,
            Status: operation.Status,
            OperationDate: operation.OperationDate,
            FiscalPeriodId: operation.FiscalPeriodId,
            PeriodFrom: header.PeriodFrom,
            PeriodTo: header.PeriodTo,
            MissedPeriodsPolicy: header.MissedPeriodsPolicy,
            ProcessedAssetCount: processedAssetCount,
            LineCount: lineCount,
            TotalAmount: totalAmount,
            RowVersion: operation.RowVersion));
    }
}
