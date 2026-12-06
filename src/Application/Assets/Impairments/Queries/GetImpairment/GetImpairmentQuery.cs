using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Enums;

namespace ERP_Government.Application.Assets.Impairments.Queries.GetImpairment;

/// <summary>
/// One impairment document with its header and carrying-amount snapshots. Lines
/// are paged (FR-116), and the direction of every line comes from the header's
/// action — the lines themselves never carry one (FR-072).
/// </summary>
[Authorize(Policy = PermissionCodes.AssetImpairmentsView)]
public record GetImpairmentQuery(
    int AssetOperationId,
    int LinePage = 1,
    int LinePageSize = 50) : IRequest<Result<PagedImpairmentDetail>>;

public record PagedImpairmentDetail(
    ImpairmentDetailResponse Impairment,
    IReadOnlyList<ImpairmentLineResponse> Lines,
    int TotalLineCount,
    int LinePage,
    int LinePageSize);

public record ImpairmentDetailResponse(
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
    decimal TotalAmount,
    decimal TotalReserveImpact,
    decimal TotalSurplusDeficitImpact,
    byte[] RowVersion);

public record ImpairmentLineResponse(
    int LineNumber,
    int AssetId,
    string AssetCode,
    decimal CarryingAmountBefore,
    decimal AccumulatedImpairmentBefore,
    decimal RecoverableAmount,
    decimal Amount,
    decimal CarryingAmountAfter,
    decimal? RecoveryCeiling,
    decimal ReserveImpact,
    decimal SurplusDeficitImpact,
    string Reason,
    string? Notes);

public class GetImpairmentQueryHandler(
    IApplicationDbContext context) : IRequestHandler<GetImpairmentQuery, Result<PagedImpairmentDetail>>
{
    public async Task<Result<PagedImpairmentDetail>> Handle(
        GetImpairmentQuery request, CancellationToken cancellationToken)
    {
        var header = await context.AssetImpairments
            .FirstOrDefaultAsync(h => h.AssetOperationId == request.AssetOperationId, cancellationToken);

        if (header is null)
            return Result<PagedImpairmentDetail>.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.NotFound,
                "لا يوجد انخفاض قيمة بالرقم المطلوب.");

        var operation = await context.AssetOperations
            .FirstOrDefaultAsync(o => o.Id == header.AssetOperationId, cancellationToken);

        if (operation is null)
            return Result<PagedImpairmentDetail>.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.NotFound,
                "عملية انخفاض القيمة غير موجودة.");

        var lineQuery = context.AssetImpairmentLines
            .Where(l => l.AssetOperationId == header.AssetOperationId)
            .OrderBy(l => l.LineNumber);

        var totalLineCount = await lineQuery.CountAsync(cancellationToken);
        var totals = await lineQuery
            .GroupBy(l => 1)
            .Select(g => new
            {
                LineCount = g.Count(),
                Amount = g.Sum(l => l.Amount),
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
            .Select(l => new ImpairmentLineResponse(
                l.LineNumber,
                l.AssetId,
                assetCodes.GetValueOrDefault(l.AssetId, string.Empty),
                l.CarryingAmountBefore,
                l.AccumulatedImpairmentBefore,
                l.RecoverableAmount,
                l.Amount,
                l.CarryingAmountAfter,
                l.RecoveryCeiling,
                l.ReserveImpact,
                l.SurplusDeficitImpact,
                l.Reason,
                l.Notes))
            .ToList();

        var detail = new ImpairmentDetailResponse(
            header.AssetOperationId,
            operation.OperationNumber,
            operation.Status,
            operation.OperationDate,
            header.ImpairmentAction,
            header.AssessmentBasis,
            header.AssessorName,
            header.ReportNumber,
            header.ReportDate,
            totals?.LineCount ?? 0,
            totals?.Amount ?? 0m,
            totals?.ReserveImpact ?? 0m,
            totals?.SurplusDeficitImpact ?? 0m,
            operation.RowVersion);

        return Result<PagedImpairmentDetail>.Success(
            new PagedImpairmentDetail(detail, lineResponses, totalLineCount,
                request.LinePage, request.LinePageSize));
    }
}
