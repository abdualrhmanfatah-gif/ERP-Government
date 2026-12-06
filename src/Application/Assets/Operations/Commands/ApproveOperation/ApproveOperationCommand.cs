using ERP_Government.Application.Assets.Operations.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.Assets.Operations.Commands.ApproveOperation;

/// <summary>
/// FR-013, FR-113: <c>Submitted → Approved</c>, refusing the preparer and any
/// modifier of the current review cycle.
/// </summary>
[Authorize]
public record ApproveOperationCommand(
    int AssetOperationId,
    byte[] RowVersion,
    string? Comments) : IRequest<Result>;

public class ApproveOperationCommandHandler(
    IApplicationDbContext context,
    IIdentityService identityService,
    IUser user) : IRequestHandler<ApproveOperationCommand, Result>
{
    public async Task<Result> Handle(ApproveOperationCommand request, CancellationToken ct)
    {
        var operation = await context.AssetOperations
            .FirstOrDefaultAsync(o => o.Id == request.AssetOperationId, ct);

        if (operation is null)
            return Result.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.NotFound,
                "أمر الأصل غير موجود", nameof(ApproveOperationCommand.AssetOperationId));

        var authorized = await AssetOperationAuthorization.EnsureAsync(
            identityService, user, operation, AssetOperationAction.Approve);
        if (!authorized.Succeeded)
            return authorized;

        var concurrency = AssetOperationConcurrency.Check(operation.RowVersion, request.RowVersion);
        if (concurrency is not null)
            return concurrency;

        if (operation.Status != AssetOperationStatus.Submitted)
            return Result.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.BusinessRule,
                "لا يمكن اعتماد أمر إلا إذا كان في حالة مُرسلة", nameof(ApproveOperationCommand.AssetOperationId));

        if (user.Id is not int currentUserId)
            return Result.Failure(
                ErrorCodes.Request.Forbidden, ErrorCategory.Authorization,
                "المستخدم الحالي غير معروف");

        // FR-113: separation of duties. The preparer cannot approve, and neither can
        // anyone who touched the document in the cycle currently under review.
        var notPreparer = AssetOperationAuthorization.EnsureNotPreparer(currentUserId, operation);
        if (!notPreparer.Succeeded)
            return notPreparer;

        var modifiedInCurrentCycle = await context.ApprovalHistory
            .AnyAsync(h =>
                h.DocumentType == AssetOperationHistory.DocumentType
                && h.DocumentId == operation.Id
                && h.ApproverUserId == currentUserId
                && h.Action == ERP_Government.Domain.Security.Enums.ApprovalAction.Submit,
                ct);

        if (modifiedInCurrentCycle)
            return Result.Failure(
                ErrorCodes.Request.Forbidden, ErrorCategory.Authorization,
                "لا يمكن لمن شارك في إعداد هذه النسخة من الوثيقة واعتمادها");

        operation.Status = AssetOperationStatus.Approved;
        operation.ApprovedById = currentUserId;
        operation.ApprovedAt = DateTimeOffset.UtcNow;

        try
        {
            await context.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure(
                ErrorCodes.Request.ConcurrencyConflict, ErrorCategory.Conflict,
                "تم تعديل أمر الأصل من قبل مستخدم آخر؛ أعد التحميل ثم أعد المحاولة");
        }

        return Result.Success();
    }
}

public class ApproveOperationCommandValidator : AbstractValidator<ApproveOperationCommand>
{
    public ApproveOperationCommandValidator()
    {
        RuleFor(x => x.AssetOperationId)
            .GreaterThan(0).WithMessage("رقم أمر الأصل مطلوب");

        RuleFor(x => x.RowVersion)
            .NotEmpty().WithMessage("رقم الإصدار مطلوب للتحكم في التزامن");

        RuleFor(x => x.Comments)
            .MaximumLength(1000).WithMessage("التعليق يتجاوز 1000 حرف");
    }
}