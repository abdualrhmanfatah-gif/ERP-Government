using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.Assets.Revaluations.Commands.AddRevaluationLine;

/// <summary>
/// FR-066…FR-068, contracts §7: adds one asset's before/after snapshot to a draft
/// revaluation. The "before" side comes from the valuation projection — the gross
/// side is rolled up with any prior net revaluation so the identity
/// <c>Book = Gross − AccumDep − AccumImp</c> holds on the stored values — and the
/// "after" side must satisfy the same identity. The signed difference and the
/// reserve/surplus split are recorded here; the identity, the difference, and the
/// group scope are re-verified at execution.
/// </summary>
[Authorize(Policy = PermissionCodes.AssetRevaluationsPrepare)]
public record AddRevaluationLineCommand(
    int AssetOperationId,
    int AssetId,
    decimal NewGrossAmount,
    decimal NewAccumulatedDepreciation,
    decimal NewAccumulatedImpairment,
    decimal NewBookValue,
    string? Notes = null) : IRequest<Result<int>>;

/// <summary>The created line's number within the operation.</summary>
public class AddRevaluationLineCommandHandler(
    IApplicationDbContext context,
    IAssetValuationService valuations) : IRequestHandler<AddRevaluationLineCommand, Result<int>>
{
    public async Task<Result<int>> Handle(AddRevaluationLineCommand request, CancellationToken ct)
    {
        var operation = await context.AssetOperations
            .FirstOrDefaultAsync(o => o.Id == request.AssetOperationId, ct);
        if (operation is null || operation.OperationType != AssetOperationType.Revaluation)
            return Result<int>.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.NotFound,
                "عملية إعادة التقييم غير موجودة.",
                nameof(AddRevaluationLineCommand.AssetOperationId));

        if (operation.Status != AssetOperationStatus.Draft)
            return Result<int>.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.BusinessRule,
                "لا تُعدَّل أسطر إعادة التقييم إلا قبل إرسالها للاعتماد.",
                nameof(AddRevaluationLineCommand.AssetOperationId));

        var header = await context.AssetRevaluations
            .FirstOrDefaultAsync(h => h.AssetOperationId == operation.Id, ct);
        if (header is null)
            return Result<int>.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.BusinessRule,
                "رأس إعادة التقييم غير موجود لهذه العملية.",
                nameof(AddRevaluationLineCommand.AssetOperationId));

        var asset = await context.Assets
            .FirstOrDefaultAsync(a => a.Id == request.AssetId, ct);
        if (asset is null)
            return Result<int>.Failure(
                ErrorCodes.Assets.AssetNotFound, ErrorCategory.NotFound,
                "الأصل غير موجود.", nameof(AddRevaluationLineCommand.AssetId));

        // FR-065: every asset belongs to the header's group.
        if (asset.AssetGroupId != header.AssetGroupId)
            return Result<int>.Failure(
                ErrorCodes.Assets.RevaluationAssetGroupMismatch, ErrorCategory.BusinessRule,
                "الأصل لا ينتمي إلى مجموعة عملية إعادة التقييم.",
                nameof(AddRevaluationLineCommand.AssetId));

        var duplicated = await context.AssetRevaluationLines
            .AnyAsync(l => l.AssetOperationId == operation.Id && l.AssetId == asset.Id, ct);
        if (duplicated)
            return Result<int>.Failure(
                ErrorCodes.Request.ValidationFailed, ErrorCategory.Validation,
                "هذا الأصل مُدرج بالفعل في هذه العملية.",
                nameof(AddRevaluationLineCommand.AssetId));

        var before = await valuations.GetValueAsync(asset.Id, operation.OperationDate, ct);

        var line = new AssetRevaluationLine
        {
            AssetOperationId = operation.Id,
            LineNumber = await context.AssetRevaluationLines
                .CountAsync(l => l.AssetOperationId == operation.Id, ct) + 1,
            AssetId = asset.Id,
            OldGrossAmount = before.GrossRegistrationAmount + before.NetCostAddition + before.NetRevaluation,
            OldAccumulatedDepreciation = before.AccumulatedDepreciation,
            OldAccumulatedImpairment = before.AccumulatedImpairment,
            OldBookValue = before.CurrentValue,
            NewGrossAmount = request.NewGrossAmount,
            NewAccumulatedDepreciation = request.NewAccumulatedDepreciation,
            NewAccumulatedImpairment = request.NewAccumulatedImpairment,
            NewBookValue = request.NewBookValue,
            Notes = request.Notes
        };

        // FR-067: both identities hold before anything is stored — the side read
        // from the projection and the side the caller offers.
        if (line.OldBookValue
            != line.OldGrossAmount - line.OldAccumulatedDepreciation - line.OldAccumulatedImpairment)
            return Result<int>.Failure(
                ErrorCodes.Assets.RevaluationBookValueMismatch, ErrorCategory.BusinessRule,
                "القيمة الدفترية قبل التقييم لا تطابق الإجمالي ناقص المجمعات.",
                nameof(AddRevaluationLineCommand.NewBookValue));

        if (line.NewBookValue
            != line.NewGrossAmount - line.NewAccumulatedDepreciation - line.NewAccumulatedImpairment)
            return Result<int>.Failure(
                ErrorCodes.Assets.RevaluationBookValueMismatch, ErrorCategory.BusinessRule,
                "القيمة الدفترية الجديدة لا تطابق الإجمالي ناقص المجمعات.",
                nameof(AddRevaluationLineCommand.NewBookValue));

        line.RevaluationAmount = line.NewBookValue - line.OldBookValue;

        // FR-068: an upward difference lands on the reserve, a downward one on
        // surplus/deficit; the split records the policy's effect and always adds
        // up to the difference.
        line.ReserveImpact = line.RevaluationAmount > 0m ? line.RevaluationAmount : 0m;
        line.SurplusDeficitImpact = line.RevaluationAmount < 0m ? line.RevaluationAmount : 0m;

        context.AssetRevaluationLines.Add(line);

        try
        {
            await context.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result<int>.Failure(
                ErrorCodes.Request.ConcurrencyConflict, ErrorCategory.Conflict,
                "تعذّر حفظ سطر إعادة التقييم بسبب تعديل متزامن.");
        }

        return Result<int>.Success(line.LineNumber);
    }
}

public class AddRevaluationLineCommandValidator : AbstractValidator<AddRevaluationLineCommand>
{
    public AddRevaluationLineCommandValidator()
    {
        RuleFor(x => x.AssetOperationId)
            .GreaterThan(0).WithMessage("يجب تحديد عملية إعادة التقييم.");

        RuleFor(x => x.NewGrossAmount)
            .GreaterThanOrEqualTo(0m).WithMessage("إجمالي ما بعد التقييم قيمة أساس لا تُقبل سالبة.");

        RuleFor(x => x.NewAccumulatedDepreciation)
            .GreaterThanOrEqualTo(0m).WithMessage("مجمع الإهلاك الجديد لا يُقبل سالبًا.");

        RuleFor(x => x.NewAccumulatedImpairment)
            .GreaterThanOrEqualTo(0m).WithMessage("مجمع الانخفاض الجديد لا يُقبل سالبًا.");

        RuleFor(x => x.NewBookValue)
            .GreaterThanOrEqualTo(0m).WithMessage("القيمة الدفترية الجديدة لا تُقبل سالبة.");
    }
}
