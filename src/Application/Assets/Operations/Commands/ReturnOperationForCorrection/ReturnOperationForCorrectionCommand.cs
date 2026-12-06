using ERP_Government.Application.Assets.Operations.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Application.Security.Common;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Security.Enums;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.Assets.Operations.Commands.ReturnOperationForCorrection;

/// <summary>
/// FR-013a, FR-013b: the single permitted backward edge, <c>Submitted → Draft</c>.
/// </summary>
/// <remarks>
/// Distinct from cancellation in every respect: it needs the return-for-correction
/// permission rather than the cancel one, it requires a reason (FR-014), and it
/// writes a permanent decision record so the review history shows a return rather
/// than a fresh submission (FR-013b). Both re-read the operation under its
/// <c>RowVersion</c>, so a return racing an approval has exactly one winner.
/// </remarks>
[Authorize]
public record ReturnOperationForCorrectionCommand(
    int AssetOperationId,
    byte[] RowVersion,
    string Reason) : IRequest<Result>;

public class ReturnOperationForCorrectionCommandHandler(
    IApplicationDbContext context,
    IIdentityService identityService,
    IUser user,
    IApprovalService approvalService) : IRequestHandler<ReturnOperationForCorrectionCommand, Result>
{
    public async Task<Result> Handle(ReturnOperationForCorrectionCommand request, CancellationToken ct)
    {
        var operation = await context.AssetOperations
            .FirstOrDefaultAsync(o => o.Id == request.AssetOperationId, ct);

        if (operation is null)
            return Result.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.NotFound,
                "أمر الأصل غير موجود", nameof(ReturnOperationForCorrectionCommand.AssetOperationId));

        var authorized = await AssetOperationAuthorization.EnsureAsync(
            identityService, user, operation, AssetOperationAction.ReturnForCorrection);
        if (!authorized.Succeeded)
            return authorized;

        // FR-014: the reason is mandatory, and whitespace is not a reason.
        if (string.IsNullOrWhiteSpace(request.Reason))
            return Result.Failure(
                ErrorCodes.Assets.CorrectionReasonRequired, ErrorCategory.Validation,
                "سبب الإعادة للتعديل مطلوب", nameof(ReturnOperationForCorrectionCommand.Reason));

        var concurrency = AssetOperationConcurrency.Check(operation.RowVersion, request.RowVersion);
        if (concurrency is not null)
            return concurrency;

        // A return only exists out of Submitted. Approved has its own cancellation
        // procedure, and Cancelled is terminal (FR-013, FR-013d).
        if (operation.Status != AssetOperationStatus.Submitted)
            return Result.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.BusinessRule,
                "لا يمكن الإعادة للتعديل إلا من حالة مُرسلة", nameof(ReturnOperationForCorrectionCommand.AssetOperationId));

        // The rule that governs this decision, in the shape the permanent record keeps
        // it: the named return-for-correction permission of this operation type — the
        // permission is the gate, there is no role matrix to evaluate (FR-111).
        var rule = new ApprovalRuleResult
        {
            Sequence = 1,
            RequiredRole = AssetOperationPermissions.For(
                operation.OperationType, AssetOperationAction.ReturnForCorrection)
        };

        // FR-013b: the decision belongs to the cycle it ends, so a later resubmission
        // reads as its own cycle rather than as a continuation of this one.
        var cycle = await context.ApprovalHistory
            .CountAsync(h =>
                h.DocumentType == AssetOperationHistory.DocumentType
                && h.DocumentId == operation.Id
                && h.Action == ApprovalAction.Submit, ct);

        var previousStatus = operation.Status;
        var previousReason = operation.Reason;

        operation.Status = AssetOperationStatus.Draft;
        operation.Reason = request.Reason.Trim();

        ApprovalResult recorded;
        try
        {
            // FR-013b: recorded through the approval service, so the decider, the time,
            // the reason and the evaluated rule land in one atomic save together with
            // the status change — a racing approval still has exactly one winner.
            recorded = await approvalService.ValidateAndRecordAsync(
                AssetOperationHistory.DocumentType,
                operation.Id,
                user.Id!.Value,
                decision: "ReturnedForCorrection",
                reason: operation.Reason,
                evaluationResults: [rule],
                ct,
                approvalStep: Math.Max(cycle, 1),
                action: ApprovalAction.Return);
        }
        catch (DbUpdateConcurrencyException)
        {
            operation.Status = previousStatus;
            operation.Reason = previousReason;

            return Result.Failure(
                ErrorCodes.Request.ConcurrencyConflict, ErrorCategory.Conflict,
                "تم تعديل أمر الأصل من قبل مستخدم آخر؛ أعد التحميل ثم أعد المحاولة");
        }

        if (!recorded.Success)
        {
            // Nothing was written, so nothing may be left pending behind the failure.
            operation.Status = previousStatus;
            operation.Reason = previousReason;

            return Result.Failure(
                ErrorCodes.Request.InternalError, ErrorCategory.Internal,
                "تعذّر تسجيل قرار إعادة للتعديل في سجل الموافقات");
        }

        return Result.Success();
    }
}

public class ReturnOperationForCorrectionCommandValidator : AbstractValidator<ReturnOperationForCorrectionCommand>
{
    public ReturnOperationForCorrectionCommandValidator()
    {
        RuleFor(x => x.AssetOperationId)
            .GreaterThan(0).WithMessage("رقم أمر الأصل مطلوب");

        RuleFor(x => x.RowVersion)
            .NotEmpty().WithMessage("رقم الإصدار مطلوب للتحكم في التزامن");

        RuleFor(x => x.Reason)
            .NotEmpty().WithMessage("سبب الإعادة للتعديل مطلوب")
            .MaximumLength(1000).WithMessage("سبب الإعادة للتعديل يتجاوز 1000 حرف");
    }
}