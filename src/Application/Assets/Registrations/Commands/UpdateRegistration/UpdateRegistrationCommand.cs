using ERP_Government.Application.Assets.Operations.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.Assets.Registrations.Commands.UpdateRegistration;

/// <summary>
/// Q14: edits the registration header while the document is still a Draft. The
/// source and the accounting mode lock the moment the first line exists — they
/// define what the lines may cite — while the date, counter account, document
/// number, and notes stay editable. The fiscal period is re-derived from the new
/// date and must be open; a locked period refuses the move.
/// </summary>
[Authorize(Policy = PermissionCodes.AssetRegistrationsPrepare)]
public record UpdateRegistrationCommand(
    int AssetOperationId,
    DateOnly OperationDate,
    AssetRegistrationSource? SourceType,
    AccountingMode? AccountingMode,
    int? CounterAccountId,
    string? DocumentNumber,
    string? Notes,
    byte[] RowVersion) : IRequest<Result>;

public class UpdateRegistrationCommandHandler(
    IApplicationDbContext context) : IRequestHandler<UpdateRegistrationCommand, Result>
{
    public async Task<Result> Handle(UpdateRegistrationCommand request, CancellationToken ct)
    {
        var operation = await context.AssetOperations
            .FirstOrDefaultAsync(o => o.Id == request.AssetOperationId, ct);
        if (operation is null || operation.OperationType != AssetOperationType.Registration)
            return Result.Failure(
                ErrorCodes.Assets.RegistrationNotFound, ErrorCategory.NotFound,
                "عملية التسجيل غير موجودة", nameof(UpdateRegistrationCommand.AssetOperationId));

        if (operation.Status != AssetOperationStatus.Draft)
            return Result.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.BusinessRule,
                "لا يُعدَّل رأس التسجيل إلا في حالة المسودة",
                nameof(UpdateRegistrationCommand.AssetOperationId));

        if (AssetOperationConcurrency.Check(operation.RowVersion, request.RowVersion) is { } concurrency)
            return concurrency;

        var header = await context.AssetRegistrations
            .FirstOrDefaultAsync(r => r.AssetOperationId == request.AssetOperationId, ct);
        if (header is null)
            return Result.Failure(
                ErrorCodes.Assets.RegistrationNotFound, ErrorCategory.NotFound,
                "رأس التسجيل غير موجود لهذه العملية",
                nameof(UpdateRegistrationCommand.AssetOperationId));

        var hasLines = await context.AssetRegistrationLines
            .AnyAsync(l => l.AssetOperationId == request.AssetOperationId, ct);

        // The source and the accounting mode define what the lines cite, so the
        // first line freezes them; the remaining header fields keep editing.
        if (hasLines)
        {
            if (request.SourceType is { } newSource && newSource != header.SourceType)
                return Result.Failure(
                    ErrorCodes.Assets.RegistrationHeaderLocked, ErrorCategory.BusinessRule,
                    "لا يُعدَّل مصدر التسجيل بعد إضافة البنود؛ أنشئ مستندًا جديدًا",
                    nameof(UpdateRegistrationCommand.SourceType));

            if (request.AccountingMode is { } newMode && newMode != header.AccountingMode)
                return Result.Failure(
                    ErrorCodes.Assets.RegistrationHeaderLocked, ErrorCategory.BusinessRule,
                    "لا تُعدَّل طريقة المحاسبة بعد إضافة البنود؛ أنشئ مستندًا جديدًا",
                    nameof(UpdateRegistrationCommand.AccountingMode));
        }

        var sourceType = request.SourceType ?? header.SourceType;
        var accountingMode = request.AccountingMode ?? header.AccountingMode;

        var counterAccountId = request.CounterAccountId ?? header.CounterAccountId;
        if (accountingMode == AccountingMode.CreateEntry)
        {
            if (counterAccountId is not int effectiveCounterAccountId)
                return Result.Failure(
                    ErrorCodes.Assets.RegistrationCounterAccountRequired, ErrorCategory.Validation,
                    "الحساب المقابل مطلوب عند إنشاء قيد محاسبي",
                    nameof(UpdateRegistrationCommand.CounterAccountId));

            if (!await context.Accounts.AnyAsync(a => a.Id == effectiveCounterAccountId, ct))
                return Result.Failure(
                    ErrorCodes.Assets.RegistrationCounterAccountRequired, ErrorCategory.NotFound,
                    "الحساب المقابل غير موجود",
                    nameof(UpdateRegistrationCommand.CounterAccountId));
        }
        else
        {
            counterAccountId = null;
        }

        var documentNumber = request.DocumentNumber ?? header.DocumentNumber;
        if (sourceType == AssetRegistrationSource.Direct
            && string.IsNullOrWhiteSpace(documentNumber))
        {
            return Result.Failure(
                ErrorCodes.Assets.RegistrationDocumentRequired, ErrorCategory.Validation,
                "التسجيل المباشر يتطلب مرجع مستند مبرِّر",
                nameof(UpdateRegistrationCommand.DocumentNumber));
        }

        // The date re-derives its own fiscal period; a locked period refuses the move.
        var period = await context.FiscalPeriods
            .Where(p => p.StartDate <= request.OperationDate && request.OperationDate <= p.EndDate)
            .Select(p => new { p.Id, p.IsLockedForPosting })
            .FirstOrDefaultAsync(ct);

        if (period is { IsLockedForPosting: true })
            return Result.Failure(
                ErrorCodes.Assets.PeriodLocked, ErrorCategory.BusinessRule,
                "الفترة المالية مقفلة؛ يُمنع تعديل التاريخ داخلها",
                nameof(UpdateRegistrationCommand.OperationDate));

        operation.OperationDate = request.OperationDate;
        operation.FiscalPeriodId = period?.Id;
        operation.Notes = request.Notes;
        header.SourceType = sourceType;
        header.AccountingMode = accountingMode;
        header.CounterAccountId = counterAccountId;
        header.DocumentNumber = documentNumber;

        try
        {
            await context.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure(
                ErrorCodes.Request.ConcurrencyConflict, ErrorCategory.Conflict,
                "تم تعديل عملية التسجيل من قبل مستخدم آخر؛ أعد التحميل ثم أعد المحاولة");
        }

        return Result.Success();
    }
}

public class UpdateRegistrationCommandValidator : AbstractValidator<UpdateRegistrationCommand>
{
    public UpdateRegistrationCommandValidator()
    {
        RuleFor(x => x.AssetOperationId)
            .GreaterThan(0).WithMessage("رقم العملية مطلوب");

        RuleFor(x => x.OperationDate)
            .NotEmpty().WithMessage("تاريخ العملية مطلوب");

        RuleFor(x => x.DocumentNumber)
            .MaximumLength(100).WithMessage("رقم المستند لا يتجاوز 100 حرف");

        RuleFor(x => x.Notes)
            .MaximumLength(2000).WithMessage("الملاحظات لا تتجاوز 2000 حرف");

        RuleFor(x => x.RowVersion)
            .NotEmpty().WithMessage("رقم الإصدار مطلوب للتحكم في التزامن");
    }
}
