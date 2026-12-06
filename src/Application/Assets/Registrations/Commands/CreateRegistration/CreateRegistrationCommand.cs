using ERP_Government.Application.Assets.Receipts.Common;
using ERP_Government.Application.Assets.Registrations.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Application.FinancialSettings.Common.Services;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.Assets.Registrations.Commands.CreateRegistration;

/// <summary>
/// FR-037, FR-049: creates the draft <see cref="AssetOperation"/> and its
/// registration header in one transaction, so the operation and the header are
/// never separable. The header fixes the source, the accounting mode, the
/// supporting document a direct registration justifies itself with, and the
/// counter account an entry-producing registration credits.
/// </summary>
[Authorize(Policy = PermissionCodes.AssetRegistrationsPrepare)]
public record CreateRegistrationCommand(
    DateOnly OperationDate,
    AssetRegistrationSource SourceType,
    AccountingMode AccountingMode,
    int? CounterAccountId,
    string? DocumentNumber,
    string? Notes) : IRequest<Result<int>>;

public class CreateRegistrationCommandHandler(
    IApplicationDbContext context,
    IDocumentSequenceService sequenceService) : IRequestHandler<CreateRegistrationCommand, Result<int>>
{
    public async Task<Result<int>> Handle(CreateRegistrationCommand request, CancellationToken ct)
    {
        if (request.AccountingMode == AccountingMode.CreateEntry)
        {
            if (request.CounterAccountId is not int counterAccountId)
                return Result<int>.Failure(
                    ErrorCodes.Assets.RegistrationCounterAccountRequired, ErrorCategory.Validation,
                    "الحساب المقابل مطلوب عند إنشاء قيد محاسبي",
                    nameof(CreateRegistrationCommand.CounterAccountId));

            if (!await context.Accounts.AnyAsync(a => a.Id == counterAccountId, ct))
                return Result<int>.Failure(
                    ErrorCodes.Assets.RegistrationCounterAccountRequired, ErrorCategory.NotFound,
                    "الحساب المقابل غير موجود",
                    nameof(CreateRegistrationCommand.CounterAccountId));
        }

        if (request.SourceType == AssetRegistrationSource.Direct
            && string.IsNullOrWhiteSpace(request.DocumentNumber))
        {
            return Result<int>.Failure(
                ErrorCodes.Assets.RegistrationDocumentRequired, ErrorCategory.Validation,
                "التسجيل المباشر يتطلب مرجع مستند مبرِّر",
                nameof(CreateRegistrationCommand.DocumentNumber));
        }

        var operationNumber = await sequenceService.GenerateNextNumberAsync(
            ReceiptSourceTypes.AssetOperationDocumentType, ct);

        var operation = new AssetOperation
        {
            OperationNumber = operationNumber,
            OperationType = AssetOperationType.Registration,
            OperationDate = request.OperationDate,
            Status = AssetOperationStatus.Draft,
            FiscalPeriodId = await context.FiscalPeriods
                .Where(p => p.StartDate <= request.OperationDate && request.OperationDate <= p.EndDate)
                .Select(p => (int?)p.Id)
                .FirstOrDefaultAsync(ct),
            Notes = request.Notes
        };

        var registration = new AssetRegistration
        {
            AssetOperation = operation,
            SourceType = request.SourceType,
            AccountingMode = request.AccountingMode,
            CounterAccountId = request.AccountingMode == AccountingMode.CreateEntry
                ? request.CounterAccountId
                : null,
            DocumentNumber = request.DocumentNumber
        };

        context.AssetRegistrations.Add(registration);

        try
        {
            await context.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result<int>.Failure(
                ErrorCodes.Request.ConcurrencyConflict, ErrorCategory.Conflict,
                "تعذّر إنشاء التسجيل بسبب تعديل متزامن.");
        }

        return Result<int>.Success(registration.AssetOperationId);
    }
}

public class CreateRegistrationCommandValidator : AbstractValidator<CreateRegistrationCommand>
{
    public CreateRegistrationCommandValidator()
    {
        RuleFor(x => x.OperationDate)
            .NotEmpty().WithMessage("تاريخ العملية مطلوب");

        RuleFor(x => x.SourceType)
            .IsInEnum().WithMessage("نوع مصدر التسجيل غير صالح");

        RuleFor(x => x.AccountingMode)
            .IsInEnum().WithMessage("أسلوب المعالجة المحاسبية غير صالح");

        RuleFor(x => x.DocumentNumber)
            .MaximumLength(100).WithMessage("رقم المستند لا يتجاوز 100 حرف");

        RuleFor(x => x.Notes)
            .MaximumLength(2000).WithMessage("الملاحظات لا تتجاوز 2000 حرف");
    }
}
