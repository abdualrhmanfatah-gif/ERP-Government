using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Enums;

namespace ERP_Government.Application.Assets.Revaluations.Queries.GetRevaluation;

/// <summary>
/// One revaluation document with its header and before/after snapshots. Lines
/// are paged (FR-116): a group can be broad, and the page size is a display
/// concern rather than a data cap.
/// </summary>
[Authorize(Policy = PermissionCodes.AssetRevaluationsView)]
public record GetRevaluationQuery(
    int AssetOperationId,
    int LinePage = 1,
    int LinePageSize = 50) : IRequest<Result<PagedRevaluationDetail>>;

public record PagedRevaluationDetail(
    RevaluationDetailResponse Revaluation,
    IReadOnlyList<RevaluationLineResponse> Lines,
    int TotalLineCount,
    int LinePage,
    int LinePageSize);

public record RevaluationDetailResponse(
    int AssetOperationId,
    string OperationNumber,
    AssetOperationStatus Status,
    DateOnly OperationDate,
    int AssetGroupId,
    string GroupCode,
    string GroupName,
    AssetRevaluationMeasurementBasis MeasurementBasis,
    AssetAccumulatedAmountsTreatment AccumulatedAmountsTreatment,
    string AppraiserName,
    string ReportNumber,
    DateOnly ReportDate,
    int LineCount,
    decimal TotalRevaluationAmount,
    decimal TotalReserveImpact,
    decimal TotalSurplusDeficitImpact,
    byte[] RowVersion);

public record RevaluationLineResponse(
    int LineNumber,
    int AssetId,
    string AssetCode,
    decimal OldGrossAmount,
    decimal OldAccumulatedDepreciation,
    decimal OldAccumulatedImpairment,
    decimal OldBookValue,
    decimal NewGrossAmount,
    decimal NewAccumulatedDepreciation,
    decimal NewAccumulatedImpairment,
    decimal NewBookValue,
    decimal RevaluationAmount,
    decimal ReserveImpact,
    decimal SurplusDeficitImpact,
    string? Notes);

public class GetRevaluationQueryHandler(
    IApplicationDbContext context) : IRequestHandler<GetRevaluationQuery, Result<PagedRevaluationDetail>>
{
    public async Task<Result<PagedRevaluationDetail>> Handle(
        GetRevaluationQuery request, CancellationToken cancellationToken)
    {
        var header = await context.AssetRevaluations
            .FirstOrDefaultAsync(h => h.AssetOperationId == request.AssetOperationId, cancellationToken);

        if (header is null)
            return Result<PagedRevaluationDetail>.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.NotFound,
                "لا توجد إعادة تقييم بالرقم المطلوب.");

        var operation = await context.AssetOperations
            .FirstOrDefaultAsync(o => o.Id == header.AssetOperationId, cancellationToken);

        if (operation is null)
            return Result<PagedRevaluationDetail>.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.NotFound,
                "عملية إعادة التقييم غير موجودة.");

        var group = await context.AssetGroups
            .FirstOrDefaultAsync(g => g.Id == header.AssetGroupId, cancellationToken);

        var lineQuery = context.AssetRevaluationLines
            .Where(l => l.AssetOperationId == header.AssetOperationId)
            .OrderBy(l => l.LineNumber);

        var totalLineCount = await lineQuery.CountAsync(cancellationToken);
        var totals = await lineQuery
            .GroupBy(l => 1)
            .Select(g => new
            {
                LineCount = g.Count(),
                RevaluationAmount = g.Sum(l => l.RevaluationAmount),
                ReserveImpact = g.Sum(l => l.ReserveImpact),
                SurplusDeficitImpact = g.Sum(l => l.SurplusDeficitImpact)
            })
            .FirstOrDefaultAsync(cancellationToken);

        var lines = await lineQuery
            .Skip((request.LinePage - 1) * request.LinePageSize)
            .Take(request.LinePageSize)
            .ToListAsync(cancellationToken);

        var assetCodes = lines.Count == 0
            ? []
            : await context.Assets
                .Where(a => lines.Select(l => l.AssetId).Contains(a.Id))
                .ToDictionaryAsync(a => a.Id, a => a.Code, cancellationToken);

        var lineResponses = lines
            .Select(l => new RevaluationLineResponse(
                l.LineNumber,
                l.AssetId,
                assetCodes.GetValueOrDefault(l.AssetId, string.Empty),
                l.OldGrossAmount,
                l.OldAccumulatedDepreciation,
                l.OldAccumulatedImpairment,
                l.OldBookValue,
                l.NewGrossAmount,
                l.NewAccumulatedDepreciation,
                l.NewAccumulatedImpairment,
                l.NewBookValue,
                l.RevaluationAmount,
                l.ReserveImpact,
                l.SurplusDeficitImpact,
                l.Notes))
            .ToList();

        var detail = new RevaluationDetailResponse(
            header.AssetOperationId,
            operation.OperationNumber,
            operation.Status,
            operation.OperationDate,
            header.AssetGroupId,
            group?.Code ?? string.Empty,
            group?.Name ?? string.Empty,
            header.MeasurementBasis,
            header.AccumulatedAmountsTreatment,
            header.AppraiserName,
            header.ReportNumber,
            header.ReportDate,
            totals?.LineCount ?? 0,
            totals?.RevaluationAmount ?? 0m,
            totals?.ReserveImpact ?? 0m,
            totals?.SurplusDeficitImpact ?? 0m,
            operation.RowVersion);

        return Result<PagedRevaluationDetail>.Success(
            new PagedRevaluationDetail(detail, lineResponses, totalLineCount,
                request.LinePage, request.LinePageSize));
    }
}
