using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Enums;

namespace ERP_Government.Application.Assets.Disposals.Queries.GetDisposal;

/// <summary>
/// One disposal document with its decision reference, its frozen snapshot, and
/// its outcome, paged (FR-116). The reason and the notes come from the
/// operation — the disposal header carries only the decision (FR-056).
/// </summary>
[Authorize(Policy = PermissionCodes.AssetDisposalsView)]
public record GetDisposalQuery(
    int AssetOperationId,
    int LinePage = 1,
    int LinePageSize = 50) : IRequest<Result<PagedDisposalDetail>>;

public record PagedDisposalDetail(
    DisposalDetailResponse Disposal,
    IReadOnlyList<DisposalLineResponse> Lines,
    int TotalLineCount,
    int LinePage,
    int LinePageSize);

public record DisposalDetailResponse(
    int AssetOperationId,
    string OperationNumber,
    AssetOperationStatus Status,
    DateOnly OperationDate,
    string DecisionReference,
    string? Reason,
    string? Notes,
    int LineCount,
    decimal TotalGainOrLoss,
    byte[] RowVersion);

public record DisposalLineResponse(
    int LineNumber,
    int AssetId,
    string AssetCode,
    AssetDisposalMethod DisposalMethod,
    decimal GrossAmountAtDisposal,
    decimal AccumulatedDepreciationAtDisposal,
    decimal AccumulatedImpairmentAtDisposal,
    decimal BookValueAtDisposal,
    int? RecipientPartyId,
    int? SaleCurrencyId,
    decimal? SaleProceeds,
    decimal? ExchangeRateToBase,
    decimal SaleProceedsBase,
    decimal DisposalCostBase,
    decimal NetProceedsBase,
    decimal GainOrLoss,
    string? ExclusionDocumentReference,
    string? Notes);

public class GetDisposalQueryHandler(
    IApplicationDbContext context) : IRequestHandler<GetDisposalQuery, Result<PagedDisposalDetail>>
{
    public async Task<Result<PagedDisposalDetail>> Handle(
        GetDisposalQuery request, CancellationToken cancellationToken)
    {
        var header = await context.AssetDisposals
            .FirstOrDefaultAsync(h => h.AssetOperationId == request.AssetOperationId, cancellationToken);

        if (header is null)
            return Result<PagedDisposalDetail>.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.NotFound,
                "لا توجد عمليات استبعاد بالرقم المطلوب.");

        var operation = await context.AssetOperations
            .FirstOrDefaultAsync(o => o.Id == header.AssetOperationId, cancellationToken);

        if (operation is null)
            return Result<PagedDisposalDetail>.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.NotFound,
                "عملية الاستبعاد غير موجودة.");

        var lineQuery = context.AssetDisposalLines
            .Where(l => l.AssetOperationId == header.AssetOperationId)
            .OrderBy(l => l.LineNumber);

        var totalLineCount = await lineQuery.CountAsync(cancellationToken);
        var totalGainOrLoss = await lineQuery.SumAsync(l => (decimal?)l.GainOrLoss, cancellationToken) ?? 0m;

        var lines = await lineQuery
            .Skip((request.LinePage - 1) * request.LinePageSize)
            .Take(request.LinePageSize)
            .ToListAsync(cancellationToken);

        var assetIds = lines.Select(l => l.AssetId).Distinct().ToList();
        var assetCodes = await context.Assets
            .Where(a => assetIds.Contains(a.Id))
            .ToDictionaryAsync(a => a.Id, a => a.Code, cancellationToken);

        var lineResponses = lines
            .Select(l => new DisposalLineResponse(
                l.LineNumber,
                l.AssetId,
                assetCodes.GetValueOrDefault(l.AssetId, string.Empty),
                l.DisposalMethod,
                l.GrossAmountAtDisposal,
                l.AccumulatedDepreciationAtDisposal,
                l.AccumulatedImpairmentAtDisposal,
                l.BookValueAtDisposal,
                l.RecipientPartyId,
                l.SaleCurrencyId,
                l.SaleProceeds,
                l.ExchangeRateToBase,
                l.SaleProceedsBase,
                l.DisposalCostBase,
                l.NetProceedsBase,
                l.GainOrLoss,
                l.ExclusionDocumentReference,
                l.Notes))
            .ToList();

        var detail = new DisposalDetailResponse(
            header.AssetOperationId,
            operation.OperationNumber,
            operation.Status,
            operation.OperationDate,
            header.DecisionReference,
            operation.Reason,
            operation.Notes,
            totalLineCount,
            totalGainOrLoss,
            operation.RowVersion);

        return Result<PagedDisposalDetail>.Success(
            new PagedDisposalDetail(detail, lineResponses, totalLineCount,
                request.LinePage, request.LinePageSize));
    }
}
