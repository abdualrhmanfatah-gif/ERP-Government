using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;

namespace ERP_Government.Application.Assets.Depreciation.Queries.GetDepreciationRunById;

[Authorize(Policy = PermissionCodes.AssetDepreciationView)]
public record GetDepreciationRunByIdQuery(int Id) : IRequest<Result<DepreciationRunDetailResponse>>;

public record DepreciationRunScheduleResponse(
    int Id,
    int AssetId,
    string AssetCode,
    string AssetName,
    string Method,
    decimal OpeningAccumulatedDepreciation,
    decimal Amount);

public record DepreciationRunDetailResponse(
    int Id,
    string RunNumber,
    int FiscalYearId,
    string FiscalYear,
    int FiscalPeriodId,
    int PeriodNumber,
    DateOnly DepreciationDate,
    string Status,
    decimal TotalDepreciation,
    string? Notes,
    int? JournalEntryId,
    string RowVersion,
    IReadOnlyList<DepreciationRunScheduleResponse> ScheduleLines);

public class GetDepreciationRunByIdQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetDepreciationRunByIdQuery, Result<DepreciationRunDetailResponse>>
{
    public async Task<Result<DepreciationRunDetailResponse>> Handle(GetDepreciationRunByIdQuery request, CancellationToken ct)
    {
        var run = await context.AssetDepreciationRuns
            .Include(r => r.FiscalYear)
            .Include(r => r.FiscalPeriod)
            .FirstOrDefaultAsync(r => r.Id == request.Id, ct);
        if (run is null)
            return Result<DepreciationRunDetailResponse>.Failure(
                ErrorCodes.Assets.DepreciationRunNotFound, ErrorCategory.NotFound, "عملية الإهلاك غير موجودة");

        var scheduleLines = await context.DepreciationScheduleLines
            .Include(s => s.Asset)
            .Where(s => s.DepreciationRunId == run.Id)
            .OrderBy(s => s.Asset!.Code)
            .Select(s => new DepreciationRunScheduleResponse(
                s.Id, s.AssetId, s.Asset!.Code, s.Asset.Name, s.Method,
                s.OpeningAccumulatedDepreciation, s.Amount))
            .ToListAsync(ct);

        var totalDepreciation = scheduleLines.Sum(s => s.Amount);

        return Result<DepreciationRunDetailResponse>.Success(new DepreciationRunDetailResponse(
            run.Id, run.RunNumber, run.FiscalYearId, run.FiscalYear!.Name,
            run.FiscalPeriodId, run.FiscalPeriod!.PeriodNumber, run.DepreciationDate,
            run.Status.ToString(), totalDepreciation, run.Notes, run.JournalEntryId,
            Convert.ToBase64String(run.RowVersion), scheduleLines));
    }
}
