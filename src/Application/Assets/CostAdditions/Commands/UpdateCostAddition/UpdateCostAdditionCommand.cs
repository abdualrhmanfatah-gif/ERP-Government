using ERP_Government.Application.Assets.Operations.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Enums;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.Assets.CostAdditions.Commands.UpdateCostAddition;

/// <summary>
/// DEP-043: edits a cost-addition document while the operation is still a Draft.
/// Every header field stays editable — including the asset, because the header is the
/// whole document — and the operation date re-derives its fiscal period, which must
/// be open.
/// </summary>
[Authorize(Policy = PermissionCodes.AssetCostAdditionsPrepare)]
public record UpdateCostAdditionCommand(
    int AssetOperationId,
    int AssetId,
    decimal Amount,
    int CurrencyId,
    int CounterAccountId,
    DateOnly OperationDate,
    string? DocumentNumber,
    DateOnly? DocumentDate,
    string? Notes,
    byte[] RowVersion) : IRequest<Result>;

public class UpdateCostAdditionCommandHandler(
    IApplicationDbContext context) : IRequestHandler<UpdateCostAdditionCommand, Result>
{
    public async Task<Result> Handle(UpdateCostAdditionCommand request, CancellationToken ct)
    {
        var operation = await context.AssetOperations
            .FirstOrDefaultAsync(o => o.Id == request.AssetOperationId, ct);
        if (operation is null || operation.OperationType != AssetOperationType.CostAddition)
            return Result.Failure(
                ErrorCodes.Assets.CostAdditionNotFound, ErrorCategory.NotFound,
                "مستند إضافة التكلفة غير موجود.",
                nameof(UpdateCostAdditionCommand.AssetOperationId));

        if (operation.Status != AssetOperationStatus.Draft)
            return Result.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.BusinessRule,
                "لا يمكن تعديل مستند إضافة التكلفة بعد مغادرة حالة المسودة.",
                nameof(UpdateCostAdditionCommand.AssetOperationId));

        if (AssetOperationConcurrency.Check(operation.RowVersion, request.RowVersion) is { } concurrency)
            return concurrency;

        var header = await context.AssetCostAdditions
            .FirstOrDefaultAsync(h => h.AssetOperationId == request.AssetOperationId, ct);
        if (header is null)
            return Result.Failure(
                ErrorCodes.Assets.CostAdditionNotFound, ErrorCategory.NotFound,
                "رأس مستند إضافة التكلفة غير موجود.",
                nameof(UpdateCostAdditionCommand.AssetOperationId));

        if (request.AssetId <= 0
            || !await context.Assets.AnyAsync(a => a.Id == request.AssetId, ct))
            return Result.Failure(
                ErrorCodes.Assets.CostAdditionAssetRequired, ErrorCategory.Validation,
                "يجب اختيار أصل موجود.", nameof(UpdateCostAdditionCommand.AssetId));

        var asset = await context.Assets
            .AsNoTracking()
            .FirstAsync(a => a.Id == request.AssetId, ct);
        if (!asset.IsActive || asset.Status == AssetAssetStatus.Draft)
            return Result.Failure(
                ErrorCodes.Assets.CostAdditionAssetNotActive, ErrorCategory.BusinessRule,
                "لا يمكن إضافة تكلفة لأصل غير مفعّل أو ما زال مسودة.",
                nameof(UpdateCostAdditionCommand.AssetId));

        if (request.Amount <= 0m)
            return Result.Failure(
                ErrorCodes.Assets.CostAdditionAmountInvalid, ErrorCategory.Validation,
                "مبلغ إضافة التكلفة يجب أن يكون أكبر من صفر.",
                nameof(UpdateCostAdditionCommand.Amount));

        if (request.CurrencyId <= 0
            || !await context.Currencies.AnyAsync(c => c.Id == request.CurrencyId && c.IsActive, ct))
            return Result.Failure(
                ErrorCodes.Assets.CostAdditionCurrencyRequired, ErrorCategory.Validation,
                "يجب اختيار عملة مفعّلة للمستند.",
                nameof(UpdateCostAdditionCommand.CurrencyId));

        if (request.CounterAccountId <= 0
            || !await context.Accounts.AnyAsync(a => a.Id == request.CounterAccountId, ct))
            return Result.Failure(
                ErrorCodes.Assets.CostAdditionCounterAccountRequired, ErrorCategory.Validation,
                "يجب اختيار الحساب المقابل (الدائن) للمستند.",
                nameof(UpdateCostAdditionCommand.CounterAccountId));

        var period = await context.FiscalPeriods
            .Where(p => p.StartDate <= request.OperationDate && request.OperationDate <= p.EndDate)
            .Select(p => new { p.Id, p.IsLockedForPosting })
            .FirstOrDefaultAsync(ct);

        if (period is { IsLockedForPosting: true })
            return Result.Failure(
                ErrorCodes.Assets.PeriodLocked, ErrorCategory.BusinessRule,
                "الفترة المالية للتاريخ المختار مقفلة ولا تقبل الترحيل.",
                nameof(UpdateCostAdditionCommand.OperationDate));

        operation.OperationDate = request.OperationDate;
        operation.FiscalPeriodId = period?.Id;
        operation.Notes = request.Notes;
        header.AssetId = request.AssetId;
        header.Amount = request.Amount;
        header.CurrencyId = request.CurrencyId;
        header.CounterAccountId = request.CounterAccountId;
        header.DocumentNumber = request.DocumentNumber?.Trim();
        header.DocumentDate = request.DocumentDate;
        header.Notes = request.Notes;

        try
        {
            await context.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure(
                ErrorCodes.Request.ConcurrencyConflict, ErrorCategory.Conflict,
                "تم تعديل المستند بواسطة مستخدم آخر؛ أعد التحميل ثم أعد المحاولة.");
        }

        return Result.Success();
    }
}

public class UpdateCostAdditionCommandValidator : AbstractValidator<UpdateCostAdditionCommand>
{
    public UpdateCostAdditionCommandValidator()
    {
        RuleFor(x => x.AssetOperationId)
            .GreaterThan(0).WithMessage("معرف العملية مطلوب.");

        RuleFor(x => x.AssetId)
            .GreaterThan(0).WithMessage("يجب اختيار الأصل.");

        RuleFor(x => x.Amount)
            .GreaterThan(0m).WithMessage("مبلغ إضافة التكلفة يجب أن يكون أكبر من صفر.");

        RuleFor(x => x.CurrencyId)
            .GreaterThan(0).WithMessage("يجب اختيار العملة.");

        RuleFor(x => x.CounterAccountId)
            .GreaterThan(0).WithMessage("يجب اختيار الحساب المقابل.");

        RuleFor(x => x.OperationDate)
            .NotEmpty().WithMessage("تاريخ العملية مطلوب.");

        RuleFor(x => x.DocumentNumber)
            .MaximumLength(100).WithMessage("رقم المستند يجب ألا يتجاوز 100 حرف.");

        RuleFor(x => x.Notes)
            .MaximumLength(1000).WithMessage("الملاحظات يجب ألا تتجاوز 1000 حرف.");

        RuleFor(x => x.RowVersion)
            .NotEmpty().WithMessage("رمز الإصدار مطلوب.");
    }
}
