using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using FluentValidation;
using MediatR;

namespace ERP_Government.Application.Assets.Receipts.Commands.RecordInspection;

/// <summary>
/// FR-036a: records the inspection outcome for one receipt line — accepted or
/// rejected. A rejected unit produces no card and no recognition at execution
/// (FR-032), so the reason is mandatory.
/// </summary>
[Authorize(Policy = PermissionCodes.AssetReceiptsInspect)]
public record RecordInspectionCommand(
    int AssetReceiptLineId,
    bool IsAccepted,
    AssetCondition? Condition,
    string? RejectionReason,
    string? Notes) : IRequest<Result>;

public class RecordInspectionCommandHandler(
    IApplicationDbContext context) : IRequestHandler<RecordInspectionCommand, Result>
{
    public async Task<Result> Handle(RecordInspectionCommand request, CancellationToken ct)
    {
        var line = await context.AssetReceiptLines
            .FirstOrDefaultAsync(l => l.Id == request.AssetReceiptLineId, ct);

        if (line is null)
            return Result.Failure(
                ErrorCodes.Assets.ReceiptSourceInvalid, ErrorCategory.NotFound,
                "سطر الاستلام غير موجود", nameof(RecordInspectionCommand.AssetReceiptLineId));

        // A line is inspected once; re-inspecting a decided line would change the
        // quantity the cap was evaluated against.
        if (line.InspectionStatus != AssetInspectionStatus.PendingInspection)
            return Result.Failure(
                ErrorCodes.Assets.ReceiptLineAlreadyAccepted, ErrorCategory.BusinessRule,
                "سبق فحص هذا السطر", nameof(RecordInspectionCommand.AssetReceiptLineId));

        if (!request.IsAccepted && string.IsNullOrWhiteSpace(request.RejectionReason))
            return Result.Failure(
                ErrorCodes.Assets.InspectionRejectionReasonRequired, ErrorCategory.Validation,
                "سبب الرفض مطلوب عند رفض الوحدة",
                nameof(RecordInspectionCommand.RejectionReason));

        line.InspectionStatus = request.IsAccepted
            ? AssetInspectionStatus.Accepted
            : AssetInspectionStatus.Rejected;

        line.Condition = request.IsAccepted ? request.Condition : null;
        line.RejectionReason = request.IsAccepted ? null : request.RejectionReason!.Trim();

        if (!string.IsNullOrWhiteSpace(request.Notes))
            line.Notes = request.Notes;

        await context.SaveChangesAsync(ct);

        return Result.Success();
    }
}

public class RecordInspectionCommandValidator : AbstractValidator<RecordInspectionCommand>
{
    public RecordInspectionCommandValidator()
    {
        RuleFor(x => x.AssetReceiptLineId)
            .GreaterThan(0).WithMessage("سطر الاستلام مطلوب");

        RuleFor(x => x.Condition)
            .IsInEnum().WithMessage("حالة الوحدة غير صالحة")
            .When(x => x.Condition.HasValue);

        RuleFor(x => x.RejectionReason)
            .NotEmpty().WithMessage("سبب الرفض مطلوب عند رفض الوحدة")
            .When(x => !x.IsAccepted)
            .MaximumLength(1000).WithMessage("سبب الرفض لا يتجاوز 1000 حرف");

        RuleFor(x => x.Notes)
            .MaximumLength(2000).WithMessage("الملاحظات لا تتجاوز 2000 حرف");
    }
}
