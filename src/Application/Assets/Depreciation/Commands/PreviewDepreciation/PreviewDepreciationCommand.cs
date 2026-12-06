using ERP_Government.Application.Assets.Depreciation.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Enums;

namespace ERP_Government.Application.Assets.Depreciation.Commands.PreviewDepreciation;

/// <summary>
/// Computes the run's charges without creating an operation, a header, or a
/// single line — the same evaluation <c>RunDepreciation</c> persists (FR-116).
/// </summary>
[Authorize(Policy = PermissionCodes.AssetDepreciationRun)]
public record PreviewDepreciationCommand(
    DateOnly PeriodFrom,
    DateOnly PeriodTo,
    MissedPeriodsPolicy? MissedPeriodsPolicy = null,
    int? AssetGroupId = null,
    IReadOnlyList<DepreciationUnitsInput>? Units = null)
    : IRequest<Result<PreviewDepreciationResult>>;

/// <summary>The computed-but-unwritten lines with the counts the run would report.</summary>
public record PreviewDepreciationResult(
    IReadOnlyList<DepreciationPreviewLine> Lines,
    int SkippedCount,
    int TotalCount);

/// <summary>One computed charge as the preview shows it (FR-078, FR-082).</summary>
public record DepreciationPreviewLine(
    int AssetId,
    string AssetCode,
    string AssetName,
    AssetDepreciationMethod Method,
    DateOnly CalculationFrom,
    DateOnly CalculationTo,
    decimal CarryingAmountBefore,
    decimal AccumulatedDepreciationBefore,
    decimal ResidualValue,
    decimal Amount);

public class PreviewDepreciationCommandHandler(
    IApplicationDbContext context,
    IAssetValuationService valuations) : IRequestHandler<PreviewDepreciationCommand, Result<PreviewDepreciationResult>>
{
    public async Task<Result<PreviewDepreciationResult>> Handle(
        PreviewDepreciationCommand request, CancellationToken ct)
    {
        IReadOnlyList<int>? scopeGroupIds = request.AssetGroupId is { } groupId ? [groupId] : null;
        var plan = await DepreciationRunPlanner.PlanAsync(
            context, valuations, request.PeriodFrom, request.PeriodTo,
            scopeGroupIds, excludeAssetOperationId: null, request.Units, ct);
        if (!plan.Succeeded)
            return Result<PreviewDepreciationResult>.Failure(
                plan.Code!, plan.Category ?? ErrorCategory.BusinessRule,
                plan.Message ?? "تعذر تجهيز معاينة الإهلاك.");

        var lines = plan.Value!.Planned
            .Select(p => new DepreciationPreviewLine(
                AssetId: p.Asset.Id,
                AssetCode: p.Asset.Code,
                AssetName: p.Asset.Name,
                Method: p.Calculation.Method,
                CalculationFrom: p.CalculationFrom,
                CalculationTo: p.CalculationTo,
                CarryingAmountBefore: p.Calculation.CarryingAmountBefore,
                AccumulatedDepreciationBefore: p.Calculation.AccumulatedDepreciationBefore,
                ResidualValue: p.ResidualValue,
                Amount: p.Calculation.Amount))
            .ToList();

        return Result<PreviewDepreciationResult>.Success(new PreviewDepreciationResult(
            Lines: lines,
            SkippedCount: plan.Value.SkippedCount,
            TotalCount: lines.Count));
    }
}

public class PreviewDepreciationCommandValidator : AbstractValidator<PreviewDepreciationCommand>
{
    public PreviewDepreciationCommandValidator()
    {
        RuleFor(x => x.PeriodTo)
            .Must((command, periodTo) => periodTo >= command.PeriodFrom)
            .WithMessage("تاريخ نهاية فترة الإهلاك يسبق تاريخ بدايتها.");
    }
}
