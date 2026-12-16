using ERP_Government.Application.Assets.Receipts.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Application.FinancialSettings.Common.Services;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.Assets.CostAdditions.Commands.CreateCostAddition;

/// <summary>
/// DEP-043: opens a cost-addition document over one asset. The header is the whole
/// document — asset, amount, document currency, and the counter account credited
/// against the asset account — and it stays editable until the operation is submitted.
/// </summary>
[Authorize(Policy = PermissionCodes.AssetCostAdditionsPrepare)]
public record CreateCostAdditionCommand(
    int AssetId,
    decimal Amount,
    int CurrencyId,
    int CounterAccountId,
    string? DocumentNumber = null,
    DateOnly? DocumentDate = null,
    string? Notes = null,
    DateOnly? OperationDate = null) : IRequest<Result<CreateCostAdditionResult>>;

/// <summary>The created document's operation identity and concurrency token.</summary>
public record CreateCostAdditionResult(int AssetOperationId, byte[] RowVersion);

public class CreateCostAdditionCommandHandler(
    IApplicationDbContext context,
    IDocumentSequenceService sequence) : IRequestHandler<CreateCostAdditionCommand, Result<CreateCostAdditionResult>>
{
    public async Task<Result<CreateCostAdditionResult>> Handle(
        CreateCostAdditionCommand request, CancellationToken ct)
    {
        if (request.AssetId <= 0)
            return Result<CreateCostAdditionResult>.Failure(
                ErrorCodes.Assets.CostAdditionAssetRequired, ErrorCategory.Validation,
                "يجب اختيار الأصل.", nameof(CreateCostAdditionCommand.AssetId));

        var asset = await context.Assets
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == request.AssetId, ct);
        if (asset is null)
            return Result<CreateCostAdditionResult>.Failure(
                ErrorCodes.Assets.AssetNotFound, ErrorCategory.NotFound,
                "الأصل غير موجود.", nameof(CreateCostAdditionCommand.AssetId));

        if (!asset.IsActive || asset.Status == AssetAssetStatus.Draft)
            return Result<CreateCostAdditionResult>.Failure(
                ErrorCodes.Assets.CostAdditionAssetNotActive, ErrorCategory.BusinessRule,
                "لا يمكن إضافة تكلفة لأصل غير مفعّل أو ما زال مسودة.",
                nameof(CreateCostAdditionCommand.AssetId));

        if (request.Amount <= 0m)
            return Result<CreateCostAdditionResult>.Failure(
                ErrorCodes.Assets.CostAdditionAmountInvalid, ErrorCategory.Validation,
                "مبلغ إضافة التكلفة يجب أن يكون أكبر من صفر.",
                nameof(CreateCostAdditionCommand.Amount));

        if (request.CurrencyId <= 0
            || !await context.Currencies.AnyAsync(c => c.Id == request.CurrencyId && c.IsActive, ct))
            return Result<CreateCostAdditionResult>.Failure(
                ErrorCodes.Assets.CostAdditionCurrencyRequired, ErrorCategory.Validation,
                "يجب اختيار عملة مفعّلة للمستند.", nameof(CreateCostAdditionCommand.CurrencyId));

        if (request.CounterAccountId <= 0
            || !await context.Accounts.AnyAsync(a => a.Id == request.CounterAccountId, ct))
            return Result<CreateCostAdditionResult>.Failure(
                ErrorCodes.Assets.CostAdditionCounterAccountRequired, ErrorCategory.Validation,
                "يجب اختيار الحساب المقابل (الدائن) للمستند.",
                nameof(CreateCostAdditionCommand.CounterAccountId));

        var operationDate = request.OperationDate ?? DateOnly.FromDateTime(DateTime.UtcNow);

        var operation = new AssetOperation
        {
            OperationNumber = await sequence.GenerateNextNumberAsync(
                ReceiptSourceTypes.AssetOperationDocumentType, ct),
            OperationType = AssetOperationType.CostAddition,
            OperationDate = operationDate,
            Status = AssetOperationStatus.Draft,
            Notes = request.Notes,
            FiscalPeriodId = await context.FiscalPeriods
                .Where(p => p.StartDate <= operationDate && operationDate <= p.EndDate)
                .Select(p => (int?)p.Id)
                .FirstOrDefaultAsync(ct)
        };

        var header = new AssetCostAddition
        {
            AssetOperation = operation,
            AssetId = request.AssetId,
            Amount = request.Amount,
            CurrencyId = request.CurrencyId,
            CounterAccountId = request.CounterAccountId,
            DocumentNumber = request.DocumentNumber?.Trim(),
            DocumentDate = request.DocumentDate,
            Notes = request.Notes
        };

        context.AssetCostAdditions.Add(header);

        try
        {
            await context.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result<CreateCostAdditionResult>.Failure(
                ErrorCodes.Request.ConcurrencyConflict, ErrorCategory.Conflict,
                "تعذّر حفظ مستند إضافة التكلفة بسبب تعديل متزامن.");
        }

        return Result<CreateCostAdditionResult>.Success(new CreateCostAdditionResult(
            operation.Id, operation.RowVersion));
    }
}

public class CreateCostAdditionCommandValidator : AbstractValidator<CreateCostAdditionCommand>
{
    public CreateCostAdditionCommandValidator()
    {
        RuleFor(x => x.AssetId)
            .GreaterThan(0).WithMessage("يجب اختيار الأصل.");

        RuleFor(x => x.Amount)
            .GreaterThan(0m).WithMessage("مبلغ إضافة التكلفة يجب أن يكون أكبر من صفر.");

        RuleFor(x => x.CurrencyId)
            .GreaterThan(0).WithMessage("يجب اختيار العملة.");

        RuleFor(x => x.CounterAccountId)
            .GreaterThan(0).WithMessage("يجب اختيار الحساب المقابل.");

        RuleFor(x => x.DocumentNumber)
            .MaximumLength(100).WithMessage("رقم المستند يجب ألا يتجاوز 100 حرف.");

        RuleFor(x => x.Notes)
            .MaximumLength(1000).WithMessage("الملاحظات يجب ألا تتجاوز 1000 حرف.");
    }
}
