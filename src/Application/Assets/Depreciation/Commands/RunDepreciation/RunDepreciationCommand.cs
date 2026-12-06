using ERP_Government.Application.Assets.Depreciation.Common;
using ERP_Government.Application.Assets.Receipts.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Security;
using ERP_Government.Application.FinancialSettings.Common.Services;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;

namespace ERP_Government.Application.Assets.Depreciation.Commands.RunDepreciation;

/// <summary>
/// One bounded batch of a depreciation run (FR-116, FR-117): the whole run is
/// evaluated first, then only the next <see cref="BatchSize"/> unwritten charges
/// are persisted. With <see cref="AssetOperationId"/> <see langword="null"/> the
/// run (operation + header) is created; a failure of the evaluation creates
/// nothing at all.
/// </summary>
[Authorize(Policy = PermissionCodes.AssetDepreciationRun)]
public record RunDepreciationCommand(
    int? AssetOperationId,
    DateOnly PeriodFrom,
    DateOnly PeriodTo,
    MissedPeriodsPolicy? MissedPeriodsPolicy = null,
    int? AssetGroupId = null,
    IReadOnlyList<DepreciationUnitsInput>? Units = null,
    int BatchSize = 1000) : IRequest<Result<RunDepreciationResult>>;

/// <summary>The progress of a run after one batch (FR-117).</summary>
public record RunDepreciationResult(
    int AssetOperationId,
    int ProcessedCount,
    int SkippedCount,
    int RemainingCount,
    bool IsComplete,
    byte[] RowVersion);

public class RunDepreciationCommandHandler(
    IApplicationDbContext context,
    IAssetValuationService valuations,
    IDocumentSequenceService sequence) : IRequestHandler<RunDepreciationCommand, Result<RunDepreciationResult>>
{
    public async Task<Result<RunDepreciationResult>> Handle(
        RunDepreciationCommand request, CancellationToken ct)
    {
        AssetOperation? operation = null;
        AssetDepreciationRun? header = null;

        if (request.AssetOperationId is { } operationId)
        {
            operation = await context.AssetOperations
                .FirstOrDefaultAsync(o => o.Id == operationId, ct);
            if (operation is null)
                return Result<RunDepreciationResult>.Failure(
                    ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.NotFound,
                    "لا توجد دفعة إهلاك بالرقم المطلوب.",
                    nameof(RunDepreciationCommand.AssetOperationId));

            if (operation.OperationType != AssetOperationType.Depreciation)
                return Result<RunDepreciationResult>.Failure(
                    ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.BusinessRule,
                    "العملية المحددة ليست دفعة إهلاك.",
                    nameof(RunDepreciationCommand.AssetOperationId));

            var statusFailure = StatusFailure(operation);
            if (statusFailure is not null)
                return Result<RunDepreciationResult>.Failure(
                    statusFailure.Value.Code, ErrorCategory.BusinessRule,
                    statusFailure.Value.Message, nameof(RunDepreciationCommand.AssetOperationId));

            header = await context.AssetDepreciationRuns
                .FirstOrDefaultAsync(h => h.AssetOperationId == operation.Id, ct);
            if (header is null)
                return Result<RunDepreciationResult>.Failure(
                    ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.BusinessRule,
                    "العملية المحددة ليس لها ترويسة دفعة إهلاك.",
                    nameof(RunDepreciationCommand.AssetOperationId));

            if (header.PeriodFrom != request.PeriodFrom || header.PeriodTo != request.PeriodTo)
                return Result<RunDepreciationResult>.Failure(
                    ErrorCodes.Assets.DepreciationPeriodInvalid, ErrorCategory.BusinessRule,
                    "الفترة المطلوبة لا تطابق فترة الدفعة المسجلة.",
                    nameof(RunDepreciationCommand.PeriodFrom));
        }

        // Plan everything before creating or writing: a refusal persists nothing.
        IReadOnlyList<int>? scopeGroupIds = request.AssetGroupId is { } groupId ? [groupId] : null;
        var plan = await DepreciationRunPlanner.PlanAsync(
            context, valuations, request.PeriodFrom, request.PeriodTo,
            scopeGroupIds, request.AssetOperationId, request.Units, ct);
        if (!plan.Succeeded)
            return Result<RunDepreciationResult>.Failure(
                plan.Code!, plan.Category ?? ErrorCategory.BusinessRule,
                plan.Message ?? "تعذر تجهيز دفعة الإهلاك.");

        var batchSize = Math.Max(1, request.BatchSize);
        var batch = plan.Value!.Planned.Take(batchSize).ToList();

        try
        {
            if (operation is null)
            {
                operation = new AssetOperation
                {
                    OperationNumber = await sequence.GenerateNextNumberAsync(
                        ReceiptSourceTypes.AssetOperationDocumentType, ct),
                    OperationType = AssetOperationType.Depreciation,
                    OperationDate = request.PeriodTo,
                    Status = AssetOperationStatus.Draft,
                    FiscalPeriodId = await context.FiscalPeriods
                        .Where(p => p.StartDate <= request.PeriodTo && request.PeriodTo <= p.EndDate)
                        .Select(p => (int?)p.Id)
                        .FirstOrDefaultAsync(ct)
                };
                context.AssetOperations.Add(operation);
                await context.SaveChangesAsync(ct);

                header = new AssetDepreciationRun
                {
                    AssetOperationId = operation.Id,
                    PeriodFrom = request.PeriodFrom,
                    PeriodTo = request.PeriodTo,
                    MissedPeriodsPolicy = request.MissedPeriodsPolicy
                };
                context.AssetDepreciationRuns.Add(header);
            }

            var lineNumber = await context.AssetDepreciationLines
                .CountAsync(l => l.AssetOperationId == operation.Id, ct);

            foreach (var planned in batch)
                context.AssetDepreciationLines.Add(ToLine(operation.Id, ++lineNumber, planned));

            await context.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result<RunDepreciationResult>.Failure(
                ErrorCodes.Request.ConcurrencyConflict, ErrorCategory.Conflict,
                "تغيرت الدفعة أثناء الحفظ؛ أعد المحاولة.");
        }

        var remaining = plan.Value.Planned.Count - batch.Count;
        return Result<RunDepreciationResult>.Success(new RunDepreciationResult(
            AssetOperationId: operation.Id,
            ProcessedCount: batch.Count,
            SkippedCount: plan.Value.SkippedCount,
            RemainingCount: remaining,
            IsComplete: remaining == 0,
            RowVersion: operation.RowVersion));
    }

    private static (string Code, string Message)? StatusFailure(AssetOperation operation) =>
        operation.Status switch
        {
            AssetOperationStatus.Cancelled =>
                (ErrorCodes.Assets.OperationCancelled, "لا يمكن استئناف دفعة إهلاك ملغاة."),
            AssetOperationStatus.Reversed =>
                (ErrorCodes.Assets.OperationNotSubmittable, "لا يمكن استئناف دفعة إهلاك معكوسة."),
            AssetOperationStatus.Completed =>
                (ErrorCodes.Assets.DepreciationAlreadyPosted, "تمت مطالبة دفعة الإهلاك بالفعل."),
            _ => null
        };

    private static AssetDepreciationLine ToLine(
        int operationId, int lineNumber, DepreciationPlannedLine planned)
    {
        var calculation = planned.Calculation;
        var method = calculation.Method;

        return new AssetDepreciationLine
        {
            AssetOperationId = operationId,
            LineNumber = lineNumber,
            AssetId = planned.Asset.Id,
            Method = method,
            CalculationFrom = planned.CalculationFrom,
            CalculationTo = planned.CalculationTo,
            CarryingAmountBefore = calculation.CarryingAmountBefore,
            AccumulatedDepreciationBefore = calculation.AccumulatedDepreciationBefore,
            ResidualValue = planned.ResidualValue,
            RemainingLifeMonths = method == AssetDepreciationMethod.StraightLine
                ? calculation.RemainingLifeMonths : null,
            DepreciationRate = method == AssetDepreciationMethod.DecliningBalance
                ? calculation.DepreciationRate : null,
            UnitsUsed = method == AssetDepreciationMethod.UnitsOfProduction
                ? calculation.UnitsUsed : null,
            RemainingUnitsBefore = method == AssetDepreciationMethod.UnitsOfProduction
                ? calculation.RemainingUnitsBefore : null,
            ProrationConvention = calculation.ProrationConvention,
            Amount = calculation.Amount
        };
    }
}

public class RunDepreciationCommandValidator : AbstractValidator<RunDepreciationCommand>
{
    public RunDepreciationCommandValidator()
    {
        RuleFor(x => x.PeriodTo)
            .Must((command, periodTo) => periodTo >= command.PeriodFrom)
            .WithMessage("تاريخ نهاية فترة الإهلاك يسبق تاريخ بدايتها.");

        RuleFor(x => x.BatchSize)
            .GreaterThan(0)
            .WithMessage("حجم الدفعة يجب أن يكون أكبر من صفر.");
    }
}
