using ERP_Government.Application.Assets.Depreciation.Common;
using ERP_Government.Application.Assets.Operations.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Events.Assets;

namespace ERP_Government.Application.Assets.Depreciation.Commands.PostDepreciation;

/// <summary>
/// The approved → posting edge of a depreciation run (FR-077, contracts §9): it
/// fires only from <c>Approved</c>, only after every batch has landed, and only as
/// one balanced system entry built from the groups' accounts — the status itself
/// waits for the ledger confirmation (FR-014a).
/// </summary>
[Authorize(Policy = PermissionCodes.AssetDepreciationPost)]
public record PostDepreciationCommand(int AssetOperationId) : IRequest<Result>;

public class PostDepreciationCommandHandler(
    IApplicationDbContext context,
    IAssetValuationService valuations) : IRequestHandler<PostDepreciationCommand, Result>
{
    public async Task<Result> Handle(PostDepreciationCommand request, CancellationToken ct)
    {
        var operation = await context.AssetOperations
            .FirstOrDefaultAsync(o => o.Id == request.AssetOperationId, ct);
        if (operation is null || operation.OperationType != AssetOperationType.Depreciation)
            return Result.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.NotFound,
                "لا توجد دفعة إهلاك بالرقم المطلوب.",
                nameof(PostDepreciationCommand.AssetOperationId));

        if (operation.Status == AssetOperationStatus.Completed)
            return Result.Failure(
                ErrorCodes.Assets.DepreciationAlreadyPosted, ErrorCategory.BusinessRule,
                "تمت مطالبة دفعة الإهلاك بالفعل.",
                nameof(PostDepreciationCommand.AssetOperationId));

        if (operation.Status == AssetOperationStatus.Cancelled)
            return Result.Failure(
                ErrorCodes.Assets.OperationCancelled, ErrorCategory.BusinessRule,
                "لا يمكن الإقفال على دفعة إهلاك ملغاة.",
                nameof(PostDepreciationCommand.AssetOperationId));

        if (operation.Status != AssetOperationStatus.Approved)
            return Result.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.BusinessRule,
                "لا يمكن الإقفال على دفعة إهلاك غير معتمدة.",
                nameof(PostDepreciationCommand.AssetOperationId));

        // FR-102 (R13): closing the run must not silently contradict a live later
        // effect on the assets it touches — the later correction is handled first.
        if (await OperationPeriodGuard.EnsureNoConflictingLaterOperationAsync(
                context, operation, ct) is { } depConflict)
            return depConflict;

        var header = await context.AssetDepreciationRuns
            .FirstOrDefaultAsync(h => h.AssetOperationId == operation.Id, ct);
        if (header is null)
            return Result.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.BusinessRule,
                "العملية ليس لها ترويسة دفعة إهلاك.",
                nameof(PostDepreciationCommand.AssetOperationId));

        var lines = await context.AssetDepreciationLines
            .Where(l => l.AssetOperationId == operation.Id)
            .Include(l => l.Asset)
            .ThenInclude(a => a!.AssetGroup)
            .ToListAsync(ct);
        if (lines.Count == 0)
            return Result.Failure(
                ErrorCodes.Assets.OperationHasNoLines, ErrorCategory.BusinessRule,
                "لا يمكن الإقفال على دفعة إهلاك بلا بنود.",
                nameof(PostDepreciationCommand.AssetOperationId));

        // Every batch must have landed: the planner's remaining work is the work
        // this run still owes, evaluated for the groups it has already touched.
        var scopeGroupIds = lines
            .Select(l => l.Asset!.AssetGroupId)
            .Distinct()
            .ToList();
        var plan = await DepreciationRunPlanner.PlanAsync(
            context, valuations, header.PeriodFrom, header.PeriodTo,
            scopeGroupIds, operation.Id, units: null, ct);
        if (!plan.Succeeded)
            return Result.Failure(
                plan.Code!, plan.Category ?? ErrorCategory.BusinessRule,
                plan.Message ?? "تعذر التحقق من اكتمال دفعة الإهلاك.");
        if (plan.Value!.Planned.Count > 0)
            return Result.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.BusinessRule,
                "لم تكتمل دفعات الإهلاك بعد؛ شغّل الدفعات المتبقية أولاً.",
                nameof(PostDepreciationCommand.AssetOperationId));

        var baseCurrencyId = await context.Currencies
            .Where(c => c.IsBase && c.IsActive)
            .Select(c => (int?)c.Id)
            .FirstOrDefaultAsync(ct);
        if (baseCurrencyId is null)
            return Result.Failure(
                ErrorCodes.FinancialSettings.CurrencyNotFound, ErrorCategory.NotFound,
                "لم يتم العثور على العملة الأساسية.");

        // Aggregate the run's approved amounts per group pair of accounts, then
        // balance one debit against one credit per pair (FR-077).
        var groups = lines
            .GroupBy(l => l.Asset!.AssetGroup!)
            .Select(g => new { Group = g.Key, Total = g.Sum(l => l.Amount) })
            .ToList();

        foreach (var entry in groups)
        {
            if (entry.Group.DepreciationExpenseAccountId is null
                || entry.Group.AccumulatedDepreciationAccountId is null)
                return Result.Failure(
                    ErrorCodes.Accounting.AccountNotFound, ErrorCategory.NotFound,
                    $"مجموعة الأصول {entry.Group.Code} ليست مرتبطة بحسابات الإهلاك.");
        }

        var total = groups.Sum(g => g.Total);
        if (total <= 0)
            return Result.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.BusinessRule,
                "لا توجد مبالغ إهلاك للمطالبة بالإقفال.");

        var narration =
            $"إهلاك الأصول عن الفترة من {header.PeriodFrom:yyyy-MM-dd} إلى {header.PeriodTo:yyyy-MM-dd}";

        var entryLines = new List<AssetOperationEntryLine>();
        foreach (var entry in groups)
        {
            entryLines.Add(new AssetOperationEntryLine
            {
                AccountId = entry.Group.DepreciationExpenseAccountId!.Value,
                CurrencyId = baseCurrencyId.Value,
                ExchangeRate = 1,
                Debit = entry.Total,
                Credit = 0,
                Description = narration
            });
            entryLines.Add(new AssetOperationEntryLine
            {
                AccountId = entry.Group.AccumulatedDepreciationAccountId!.Value,
                CurrencyId = baseCurrencyId.Value,
                ExchangeRate = 1,
                Debit = 0,
                Credit = entry.Total,
                Description = narration
            });
        }

        try
        {
            operation.RequestPostingAttempt(entryLines, narration);
            await context.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure(
                ErrorCodes.Request.ConcurrencyConflict, ErrorCategory.Conflict,
                "تغيرت الدفعة أثناء الحفظ؛ أعد المحاولة.");
        }

        return Result.Success();
    }
}

public class PostDepreciationCommandValidator : AbstractValidator<PostDepreciationCommand>
{
    public PostDepreciationCommandValidator()
    {
        RuleFor(x => x.AssetOperationId)
            .GreaterThan(0)
            .WithMessage("رقم دفعة الإهلاك غير صالح.");
    }
}
