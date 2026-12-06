using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.Assets.Impairments.Commands.AddImpairmentLine;

/// <summary>
/// FR-070…FR-075, contracts §8: adds one asset's impairment line to a draft
/// operation — the carrying amount read from the projection, the assessed
/// recoverable amount, the amount, and the mandatory reason. The carrying amount
/// after comes from the header's action (recognise subtracts, recovery adds) and
/// may never go negative; a recovery is additionally bounded by the server-derived
/// ceiling that caps its <em>after</em> value (FR-075a). Everything is re-verified
/// at execution.
/// </summary>
[Authorize(Policy = PermissionCodes.AssetImpairmentsPrepare)]
public record AddImpairmentLineCommand(
    int AssetOperationId,
    int AssetId,
    decimal Amount,
    decimal RecoverableAmount,
    decimal? RecoveryCeiling,
    string Reason,
    string? Notes = null) : IRequest<Result<int>>;

/// <summary>The created line's number within the operation.</summary>
public class AddImpairmentLineCommandHandler(
    IApplicationDbContext context,
    IAssetValuationService valuations) : IRequestHandler<AddImpairmentLineCommand, Result<int>>
{
    public async Task<Result<int>> Handle(AddImpairmentLineCommand request, CancellationToken ct)
    {
        var operation = await context.AssetOperations
            .FirstOrDefaultAsync(o => o.Id == request.AssetOperationId, ct);
        if (operation is null || operation.OperationType != AssetOperationType.Impairment)
            return Result<int>.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.NotFound,
                "عملية انخفاض القيمة غير موجودة.",
                nameof(AddImpairmentLineCommand.AssetOperationId));

        if (operation.Status != AssetOperationStatus.Draft)
            return Result<int>.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.BusinessRule,
                "لا تُعدَّل أسطر الانخفاض إلا قبل إرسالها للاعتماد.",
                nameof(AddImpairmentLineCommand.AssetOperationId));

        var header = await context.AssetImpairments
            .FirstOrDefaultAsync(h => h.AssetOperationId == operation.Id, ct);
        if (header is null)
            return Result<int>.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.BusinessRule,
                "رأس انخفاض القيمة غير موجود لهذه العملية.",
                nameof(AddImpairmentLineCommand.AssetOperationId));

        var asset = await context.Assets
            .FirstOrDefaultAsync(a => a.Id == request.AssetId, ct);
        if (asset is null)
            return Result<int>.Failure(
                ErrorCodes.Assets.AssetNotFound, ErrorCategory.NotFound,
                "الأصل غير موجود.", nameof(AddImpairmentLineCommand.AssetId));

        var duplicated = await context.AssetImpairmentLines
            .AnyAsync(l => l.AssetOperationId == operation.Id && l.AssetId == asset.Id, ct);
        if (duplicated)
            return Result<int>.Failure(
                ErrorCodes.Request.ValidationFailed, ErrorCategory.Validation,
                "هذا الأصل مُدرج بالفعل في هذه العملية.",
                nameof(AddImpairmentLineCommand.AssetId));

        if (string.IsNullOrWhiteSpace(request.Reason))
            return Result<int>.Failure(
                ErrorCodes.Assets.ImpairmentReasonRequired, ErrorCategory.Validation,
                "سبب الانخفاض إلزامي.",
                nameof(AddImpairmentLineCommand.Reason));

        if (request.Amount <= 0m)
            return Result<int>.Failure(
                ErrorCodes.Request.ValidationFailed, ErrorCategory.Validation,
                "يجب أن يكون مبلغ الانخفاض قيمة موجبة.",
                nameof(AddImpairmentLineCommand.Amount));

        var before = await valuations.GetValueAsync(asset.Id, operation.OperationDate, ct);

        var line = new AssetImpairmentLine
        {
            AssetOperationId = operation.Id,
            LineNumber = await context.AssetImpairmentLines
                .CountAsync(l => l.AssetOperationId == operation.Id, ct) + 1,
            AssetId = asset.Id,
            CarryingAmountBefore = before.CurrentValue,
            AccumulatedImpairmentBefore = before.AccumulatedImpairment,
            Amount = request.Amount,
            RecoverableAmount = request.RecoverableAmount,
            RecoveryCeiling = request.RecoveryCeiling,
            Reason = request.Reason.Trim(),
            Notes = request.Notes
        };

        line.CarryingAmountAfter = header.ImpairmentAction switch
        {
            AssetImpairmentAction.Recognise => line.CarryingAmountBefore - request.Amount,
            AssetImpairmentAction.Recover => line.CarryingAmountBefore + request.Amount,
            _ => throw new ArgumentOutOfRangeException(
                nameof(header.ImpairmentAction), header.ImpairmentAction, "إجراء اهتان غير معروف.")
        };

        if (line.CarryingAmountAfter < 0m)
            return Result<int>.Failure(
                ErrorCodes.Assets.ImpairmentCarryingAmountNegative, ErrorCategory.BusinessRule,
                "لا يمكن أن تصبح القيمة الدفترية بعد الانخفاض سالبة.",
                nameof(AddImpairmentLineCommand.Amount));

        if (header.ImpairmentAction == AssetImpairmentAction.Recover)
        {
            // FR-073: the ceiling is derived on the server from the asset's
            // recorded history — the carrying value without the accumulated
            // impairment — never taken from the caller (R23).
            var derivedCeiling = await valuations.GetRecoveryCeilingAsync(
                asset.Id, operation.OperationDate, ct);
            line.RecoveryCeiling = derivedCeiling;

            // FR-075a, D22: the ceiling bounds the value after the recovery,
            // not the recovery amount; landing exactly on it is accepted.
            if (line.CarryingAmountAfter > line.RecoveryCeiling.Value)
                return Result<int>.Failure(
                    ErrorCodes.Assets.ImpairmentRecoveryExceedsCeiling, ErrorCategory.BusinessRule,
                    $"القيمة بعد الاسترداد {line.CarryingAmountAfter} تتجاوز السقف المحسوب {line.RecoveryCeiling}.",
                    nameof(AddImpairmentLineCommand.RecoveryCeiling));
        }

        // FR-074: the reserve/surplus split records the policy's effect and adds
        // up to the signed change in carrying value.
        var delta = line.CarryingAmountAfter - line.CarryingAmountBefore;
        line.ReserveImpact = delta > 0m ? delta : 0m;
        line.SurplusDeficitImpact = delta < 0m ? delta : 0m;

        context.AssetImpairmentLines.Add(line);

        try
        {
            await context.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result<int>.Failure(
                ErrorCodes.Request.ConcurrencyConflict, ErrorCategory.Conflict,
                "تعذّر حفظ سطر الانخفاض بسبب تعديل متزامن.");
        }

        return Result<int>.Success(line.LineNumber);
    }
}

public class AddImpairmentLineCommandValidator : AbstractValidator<AddImpairmentLineCommand>
{
    public AddImpairmentLineCommandValidator()
    {
        RuleFor(x => x.AssetOperationId)
            .GreaterThan(0).WithMessage("يجب تحديد عملية انخفاض القيمة.");

        RuleFor(x => x.AssetId)
            .GreaterThan(0).WithMessage("يجب تحديد الأصل.");

        RuleFor(x => x.RecoverableAmount)
            .GreaterThanOrEqualTo(0m).WithMessage("المبلغ القابل للاسترداد لا يُقبل سالبًا.");

        RuleFor(x => x.RecoveryCeiling)
            .GreaterThanOrEqualTo(0m).When(x => x.RecoveryCeiling.HasValue)
            .WithMessage("سقف الاسترداد لا يُقبل سالبًا.");
    }
}
