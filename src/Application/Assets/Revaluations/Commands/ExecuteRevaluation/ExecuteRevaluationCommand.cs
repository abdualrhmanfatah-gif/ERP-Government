using ERP_Government.Application.Assets.Operations.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Assets.Services;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.Assets.Revaluations.Commands.ExecuteRevaluation;

/// <summary>
/// FR-067…FR-069, contracts §7: the approved → posting edge of a revaluation.
/// Both book-value identities, the signed difference, and the group scope are
/// re-verified from the stored rows — the entry legs are then derived from the
/// same rows, so the request cannot carry arithmetic the lines do not own — and
/// the status itself waits for the ledger confirmation (FR-014a).
/// </summary>
[Authorize(Policy = PermissionCodes.AssetRevaluationsExecute)]
public record ExecuteRevaluationCommand(int AssetOperationId) : IRequest<Result>;

public class ExecuteRevaluationCommandHandler(
    IApplicationDbContext context,
    IUser user) : IRequestHandler<ExecuteRevaluationCommand, Result>
{
    public async Task<Result> Handle(ExecuteRevaluationCommand request, CancellationToken ct)
    {
        var operation = await context.AssetOperations
            .FirstOrDefaultAsync(o => o.Id == request.AssetOperationId, ct);
        if (operation is null || operation.OperationType != AssetOperationType.Revaluation)
            return Result.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.NotFound,
                "عملية إعادة التقييم غير موجودة.",
                nameof(ExecuteRevaluationCommand.AssetOperationId));

        if (operation.Status == AssetOperationStatus.Cancelled)
            return Result.Failure(
                ErrorCodes.Assets.OperationCancelled, ErrorCategory.BusinessRule,
                "عملية إعادة التقييم ملغاة ولا يمكن تنفيذها.",
                nameof(ExecuteRevaluationCommand.AssetOperationId));

        if (operation.Status == AssetOperationStatus.Completed)
            return Result.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.Conflict,
                "نُفّذت عملية إعادة التقييم مسبقًا.",
                nameof(ExecuteRevaluationCommand.AssetOperationId));

        if (operation.Status != AssetOperationStatus.Approved)
            return Result.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.BusinessRule,
                "لا يُنفَّذ ما لم يكن معتمدًا.",
                nameof(ExecuteRevaluationCommand.AssetOperationId));

        // FR-102 (R13): a backdated execution must not silently contradict a live
        // later effect on the same asset — the later correction is handled first.
        if (await OperationPeriodGuard.EnsureNoConflictingLaterOperationAsync(
                context, operation, ct) is { } revalConflict)
            return revalConflict;

        var header = await context.AssetRevaluations
            .FirstOrDefaultAsync(h => h.AssetOperationId == operation.Id, ct);
        if (header is null)
            return Result.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.BusinessRule,
                "رأس إعادة التقييم غير موجود لهذه العملية.",
                nameof(ExecuteRevaluationCommand.AssetOperationId));

        var lines = await context.AssetRevaluationLines
            .Where(l => l.AssetOperationId == operation.Id)
            .Include(l => l.Asset)
            .OrderBy(l => l.LineNumber)
            .ToListAsync(ct);
        if (lines.Count == 0)
            return Result.Failure(
                ErrorCodes.Assets.OperationHasNoLines, ErrorCategory.BusinessRule,
                "لا يمكن تنفيذ إعادة التقييم دون أسطر.",
                nameof(ExecuteRevaluationCommand.AssetOperationId));

        foreach (var line in lines)
        {
            // FR-065: re-checked at execution, not only at line entry.
            if (line.Asset is null || line.Asset.AssetGroupId != header.AssetGroupId)
                return Result.Failure(
                    ErrorCodes.Assets.RevaluationAssetGroupMismatch, ErrorCategory.BusinessRule,
                    $"الأصل في السطر {line.LineNumber} لا ينتمي إلى مجموعة العملية.",
                    nameof(ExecuteRevaluationCommand.AssetOperationId));

            // FR-067: both identities, from the stored values.
            if (line.OldBookValue
                != line.OldGrossAmount - line.OldAccumulatedDepreciation - line.OldAccumulatedImpairment
                || line.NewBookValue
                != line.NewGrossAmount - line.NewAccumulatedDepreciation - line.NewAccumulatedImpairment)
                return Result.Failure(
                    ErrorCodes.Assets.RevaluationBookValueMismatch, ErrorCategory.BusinessRule,
                    $"القيمة الدفترية في السطر {line.LineNumber} لا تطابق الإجمالي ناقص المجمعات.",
                    nameof(ExecuteRevaluationCommand.AssetOperationId));

            if (line.RevaluationAmount != line.NewBookValue - line.OldBookValue)
                return Result.Failure(
                    ErrorCodes.Assets.RevaluationAmountMismatch, ErrorCategory.BusinessRule,
                    $"فرق التقييم في السطر {line.LineNumber} لا يساوي القيمة الجديدة ناقص القديمة.",
                    nameof(ExecuteRevaluationCommand.AssetOperationId));
        }

        var baseCurrencyId = await context.Currencies
            .Where(c => c.IsBase && c.IsActive)
            .Select(c => (int?)c.Id)
            .FirstOrDefaultAsync(ct);
        if (baseCurrencyId is null)
            return Result.Failure(
                ErrorCodes.FinancialSettings.CurrencyNotFound, ErrorCategory.NotFound,
                "لا توجد عملة أساس مفعّلة لإنشاء القيد.");

        var group = await context.AssetGroups
            .AsNoTracking()
            .FirstOrDefaultAsync(g => g.Id == header.AssetGroupId, ct);
        if (group is null)
            return Result.Failure(
                ErrorCodes.Assets.AssetGroupNotFound, ErrorCategory.NotFound,
                "مجموعة الأصول غير موجودة.");

        var movement = new ValuationGroupMovement(
            AssetGroupId: header.AssetGroupId,
            GrossDelta: lines.Sum(l => l.NewGrossAmount - l.OldGrossAmount),
            AccumulatedDepreciationDelta: lines.Sum(
                l => l.NewAccumulatedDepreciation - l.OldAccumulatedDepreciation),
            AccumulatedImpairmentDelta: lines.Sum(
                l => l.NewAccumulatedImpairment - l.OldAccumulatedImpairment),
            AssetAccountId: group.AssetAccountId,
            AccumulatedDepreciationAccountId: group.AccumulatedDepreciationAccountId,
            AccumulatedImpairmentAccountId: group.AccumulatedImpairmentAccountId,
            DisposalAccountId: group.DisposalAccountId);

        if (AssetValuationPostingLines.MissingAccount(movement) is { } missing)
            return Result.Failure(
                ErrorCodes.Accounting.AccountNotFound, ErrorCategory.NotFound,
                $"حساب {RoleLabel(missing)} غير مرتبط بمجموعة الأصول {group.Code}.");

        var narration =
            $"إعادة تقييم — تقرير {header.ReportNumber} بتاريخ {header.ReportDate:yyyy-MM-dd}";
        var entryLines = AssetValuationPostingLines.Build(
            [movement], baseCurrencyId.Value, narration);
        if (entryLines.Count == 0)
            return Result.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.BusinessRule,
                "لا يوجد فرق تقييم للترحيل.",
                nameof(ExecuteRevaluationCommand.AssetOperationId));

        operation.ExecutedById = user.Id;
        operation.ExecutedAt = DateTimeOffset.UtcNow;

        try
        {
            operation.RequestPostingAttempt(entryLines, narration);
            await context.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure(
                ErrorCodes.Request.ConcurrencyConflict, ErrorCategory.Conflict,
                "تعذّر تنفيذ عملية إعادة التقييم بسبب تعديل متزامن.");
        }

        return Result.Success();
    }

    private static string RoleLabel(ValuationAccountRole role) => role switch
    {
        ValuationAccountRole.AssetAccount => "الأصل",
        ValuationAccountRole.AccumulatedDepreciationAccount => "مجمع الإهلاك",
        ValuationAccountRole.AccumulatedImpairmentAccount => "مجمع الانخفاض",
        ValuationAccountRole.DisposalAccount => "الاستبعاد",
        _ => role.ToString()
    };
}

public class ExecuteRevaluationCommandValidator : AbstractValidator<ExecuteRevaluationCommand>
{
    public ExecuteRevaluationCommandValidator()
    {
        RuleFor(x => x.AssetOperationId)
            .GreaterThan(0).WithMessage("يجب تحديد عملية إعادة التقييم.");
    }
}
