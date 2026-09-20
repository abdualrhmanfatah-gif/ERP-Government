using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.FinancialSettings.Common.Services;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Assets.Services;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using ERP_Government.Application.Common.Security;

namespace ERP_Government.Application.Assets.Depreciation.Run.Commands;

[Authorize(Policy = PermissionCodes.AssetDepreciationRun)]
public record RunDepreciationCommand(
    int FiscalYearId,
    int FiscalPeriodId,
    DateOnly DepreciationDate,
    string? MissedPeriodsPolicy = null,
    string? Notes = null) : IRequest<Result<RunDepreciationResult>>;

public record RunDepreciationResult(
    int RunId,
    string RunNumber,
    int AssetsProcessed,
    decimal TotalDepreciation);

public class RunDepreciationCommandHandler(
    IApplicationDbContext context,
    IDocumentSequenceService sequenceService,
    IAssetValuationService valuationService)
    : IRequestHandler<RunDepreciationCommand, Result<RunDepreciationResult>>
{
    public async Task<Result<RunDepreciationResult>> Handle(RunDepreciationCommand request, CancellationToken ct)
    {
        var period = await context.FiscalPeriods.FindAsync([request.FiscalPeriodId], ct);
        if (period is null || period.FiscalYearId != request.FiscalYearId)
            return Failure(ErrorCodes.FinancialSettings.FiscalPeriodNotFound, "الفترة المالية غير موجودة أو لا تنتمي إلى السنة المحددة");

        if (request.DepreciationDate < period.StartDate || request.DepreciationDate > period.EndDate)
            return Failure(ErrorCodes.FinancialSettings.FiscalPeriodNotFound, "تاريخ الإهلاك يجب أن يقع داخل الفترة المالية");

        var duplicate = await context.AssetDepreciationRuns
            .AnyAsync(r => r.FiscalYearId == request.FiscalYearId && r.FiscalPeriodId == request.FiscalPeriodId, ct);
        if (duplicate)
            return Failure(ErrorCodes.Assets.DuplicateDepreciationRun, "توجد عملية إهلاك لهذه الفترة المالية بالفعل");

        var assets = await context.Assets
            .Include(a => a.AssetGroup)
            .Where(a => a.Status == "Active"
                && a.IsActive
                && a.AssetGroup != null
                && a.AssetGroup.IsActive
                && a.AssetGroup.IsDepreciable)
            .OrderBy(a => a.Id)
            .ToListAsync(ct);

        var assetIds = assets.Select(a => a.Id).ToList();
        var valuations = await valuationService.GetValuesAsync(assetIds, asOfDate: request.DepreciationDate, ct);

        var eligibleAssets = assets
            .Where(a => valuations.TryGetValue(a.Id, out var v) && DepreciationEligibilityFilter.IsEligible(a, v.AccumulatedDepreciation))
            .ToList();
        if (eligibleAssets.Count == 0)
            return Failure(ErrorCodes.Assets.NoEligibleAssets, "لا توجد أصول مستحقة للإهلاك");

        var strategy = context.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async (CancellationToken ct) =>
        {
            await using var transaction = await context.Database.BeginTransactionAsync(ct);
            var runNumber = await sequenceService.GenerateNextNumberAsync("AssetDepreciationRun", ct);
            var run = new AssetDepreciationRun
            {
                RunNumber = runNumber,
                FiscalYearId = request.FiscalYearId,
                FiscalPeriodId = request.FiscalPeriodId,
                DepreciationDate = request.DepreciationDate,
                Status = AssetDepreciationRunStatus.Draft,
                MissedPeriodsPolicy = request.MissedPeriodsPolicy,
                Notes = request.Notes
            };

            context.AssetDepreciationRuns.Add(run);
            await context.SaveChangesAsync(ct);

            var previousCounts = await context.DepreciationScheduleLines
                .GroupBy(s => s.AssetId)
                .Select(g => new { AssetId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.AssetId, x => x.Count, ct);

            foreach (var asset in eligibleAssets)
            {
                var valuation = valuations[asset.Id];
                var periodNumber = previousCounts.GetValueOrDefault(asset.Id) + 1;
                var ratePerPeriod = DepreciationCalculator.CalculateRatePerPeriod(asset, asset.DepreciationStartDate ?? asset.PurchaseDate ?? asset.ActivationDate ?? request.DepreciationDate, request.DepreciationDate);
                var calculated = DepreciationCalculator.Calculate(asset, valuation.AccumulatedDepreciation, ratePerPeriod, periodNumber, null);
                context.DepreciationScheduleLines.Add(new DepreciationScheduleLine
                {
                    DepreciationRunId = run.Id,
                    AssetId = asset.Id,
                    FiscalYearId = request.FiscalYearId,
                    FiscalPeriodId = request.FiscalPeriodId,
                    DepreciationDate = request.DepreciationDate,
                    Method = calculated.Method,
                    OpeningAccumulatedDepreciation = calculated.OpeningAccumulatedDepreciation,
                    Amount = calculated.Amount
                });
            }

            await context.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);

            var totalDepreciation = await context.DepreciationScheduleLines
                .Where(s => s.DepreciationRunId == run.Id)
                .SumAsync(s => s.Amount, ct);

            var assetsCount = await context.DepreciationScheduleLines
                .CountAsync(s => s.DepreciationRunId == run.Id, ct);

            return Result<RunDepreciationResult>.Success(
                new RunDepreciationResult(run.Id, run.RunNumber, assetsCount, totalDepreciation));
        }, ct);
    }

    private static Result<RunDepreciationResult> Failure(string code, string message) =>
        Result<RunDepreciationResult>.Failure(code, ErrorCategory.Validation, message);
}

public class RunDepreciationCommandValidator : AbstractValidator<RunDepreciationCommand>
{
    public RunDepreciationCommandValidator()
    {
        RuleFor(x => x.FiscalYearId).GreaterThan(0);
        RuleFor(x => x.FiscalPeriodId).GreaterThan(0);
        RuleFor(x => x.DepreciationDate).NotEmpty();
        RuleFor(x => x.Notes).MaximumLength(500);
    }
}
