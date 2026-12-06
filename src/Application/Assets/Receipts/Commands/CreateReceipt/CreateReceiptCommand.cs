using ERP_Government.Application.Assets.Receipts.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Application.FinancialSettings.Common.Services;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using FluentValidation;
using MediatR;

namespace ERP_Government.Application.Assets.Receipts.Commands.CreateReceipt;

/// <summary>
/// FR-023, FR-024: creates the draft <see cref="AssetOperation"/> and its receipt
/// header in one transaction, so the operation and the header are never separable.
/// </summary>
[Authorize(Policy = PermissionCodes.AssetReceiptsPrepare)]
public record CreateReceiptCommand(
    DateOnly OperationDate,
    AssetReceiptSource SourceType,
    int LocationId,
    int ReceivedByEmployeeId,
    int? SourcePurchaseOrderId,
    int? SourcePartyId,
    string? HandoverReference,
    string? Notes) : IRequest<Result<int>>;

public class CreateReceiptCommandHandler(
    IApplicationDbContext context,
    IDocumentSequenceService sequenceService) : IRequestHandler<CreateReceiptCommand, Result<int>>
{
    public async Task<Result<int>> Handle(CreateReceiptCommand request, CancellationToken ct)
    {
        if (request.LocationId <= 0)
            return Result<int>.Failure(
                ErrorCodes.Assets.ReceiptLocationRequired, ErrorCategory.Validation,
                "موقع الاستلام مطلوب", nameof(CreateReceiptCommand.LocationId));

        if (request.ReceivedByEmployeeId <= 0)
            return Result<int>.Failure(
                ErrorCodes.Assets.ReceiptEmployeeRequired, ErrorCategory.Validation,
                "الموظف المستلم مطلوب", nameof(CreateReceiptCommand.ReceivedByEmployeeId));

        // FR-024: a direct acquisition is by definition against a purchase order.
        if (request.SourceType == AssetReceiptSource.DirectAcquisition && request.SourcePurchaseOrderId is null)
            return Result<int>.Failure(
                ErrorCodes.Assets.ReceiptPurchaseOrderRequired, ErrorCategory.Validation,
                "أمر الشراء مطلوب عند الاستلام المباشر", nameof(CreateReceiptCommand.SourcePurchaseOrderId));

        if (!await context.Locations.AnyAsync(l => l.Id == request.LocationId, ct))
            return Result<int>.Failure(
                ErrorCodes.Assets.ReceiptSourceInvalid, ErrorCategory.NotFound,
                "الموقع غير موجود", nameof(CreateReceiptCommand.LocationId));

        if (!await context.Employees.AnyAsync(e => e.Id == request.ReceivedByEmployeeId, ct))
            return Result<int>.Failure(
                ErrorCodes.Assets.ReceiptSourceInvalid, ErrorCategory.NotFound,
                "الموظف غير موجود", nameof(CreateReceiptCommand.ReceivedByEmployeeId));

        if (request.SourcePurchaseOrderId is int orderId
            && !await context.PurchaseOrders.AnyAsync(p => p.Id == orderId, ct))
        {
            return Result<int>.Failure(
                ErrorCodes.Assets.ReceiptSourceInvalid, ErrorCategory.NotFound,
                "أمر الشراء غير موجود", nameof(CreateReceiptCommand.SourcePurchaseOrderId));
        }

        var operationNumber = await sequenceService.GenerateNextNumberAsync(
            ReceiptSourceTypes.AssetOperationDocumentType, ct);

        var operation = new AssetOperation
        {
            OperationNumber = operationNumber,
            OperationType = AssetOperationType.Receipt,
            OperationDate = request.OperationDate,
            Status = AssetOperationStatus.Draft,
            Notes = request.Notes
        };

        var receipt = new AssetReceipt
        {
            SourceType = request.SourceType,
            SourcePurchaseOrderId = request.SourcePurchaseOrderId,
            SourcePartyId = request.SourcePartyId,
            LocationId = request.LocationId,
            ReceivedByEmployeeId = request.ReceivedByEmployeeId,
            HandoverReference = request.HandoverReference,
            // The header's key is the operation id; binding the navigation lets EF
            // propagate the operation's (possibly temporary) key before the first
            // relational save (data-model §4.1).
            AssetOperation = operation
        };

        context.AssetOperations.Add(operation);
        context.AssetReceipts.Add(receipt);

        await context.SaveChangesAsync(ct);

        return Result<int>.Success(operation.Id);
    }
}

public class CreateReceiptCommandValidator : AbstractValidator<CreateReceiptCommand>
{
    public CreateReceiptCommandValidator()
    {
        RuleFor(x => x.OperationDate)
            .NotEmpty().WithMessage("تاريخ العملية مطلوب");

        RuleFor(x => x.SourceType)
            .IsInEnum().WithMessage("نوع المصدر غير صالح");

        RuleFor(x => x.LocationId)
            .GreaterThan(0).WithMessage("موقع الاستلام مطلوب");

        RuleFor(x => x.ReceivedByEmployeeId)
            .GreaterThan(0).WithMessage("الموظف المستلم مطلوب");

        RuleFor(x => x.HandoverReference)
            .MaximumLength(100).WithMessage("رقم التسليم لا يتجاوز 100 حرف");

        RuleFor(x => x.Notes)
            .MaximumLength(2000).WithMessage("الملاحظات لا تتجاوز 2000 حرف");
    }
}
