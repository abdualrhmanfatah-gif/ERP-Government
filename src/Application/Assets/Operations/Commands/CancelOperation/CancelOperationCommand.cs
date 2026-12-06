using ERP_Government.Application.Assets.Operations.Common;
using ERP_Government.Application.Assets.Registrations.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Common;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.Assets.Operations.Commands.CancelOperation;

/// <summary>
/// FR-013, FR-013c, FR-014: cancellation, with the <c>Approved → Cancelled</c> edge
/// guarded by the outbox rather than by a new document status or column.
/// </summary>
/// <remarks>
/// <para>
/// Cancellation is a separate procedure from return-for-correction: its own
/// permission, its own mandatory reason, its own effect (none — a cancelled operation
/// leaves no ledger trace), and its own failure code.
/// </para>
/// <para>
/// <c>Cancelled</c> is terminal (FR-013d): the handler refuses any status other than
/// <c>Draft</c>, <c>Submitted</c>, or <c>Approved</c>, which makes
/// <c>Cancelled → Completed</c> unreachable from this side, and the execution path
/// re-checks the status under its token so it is unreachable from the other.
/// </para>
/// </remarks>
[Authorize]
public record CancelOperationCommand(
    int AssetOperationId,
    byte[] RowVersion,
    string Reason) : IRequest<Result>;

public class CancelOperationCommandHandler(
    IApplicationDbContext context,
    IIdentityService identityService,
    IUser user) : IRequestHandler<CancelOperationCommand, Result>
{
    public async Task<Result> Handle(CancelOperationCommand request, CancellationToken ct)
    {
        var operation = await context.AssetOperations
            .FirstOrDefaultAsync(o => o.Id == request.AssetOperationId, ct);

        if (operation is null)
            return Result.Failure(
                ErrorCodes.Assets.OperationNotCancellable, ErrorCategory.NotFound,
                "أمر الأصل غير موجود", nameof(CancelOperationCommand.AssetOperationId));

        var authorized = await AssetOperationAuthorization.EnsureAsync(
            identityService, user, operation, AssetOperationAction.Cancel);
        if (!authorized.Succeeded)
            return authorized;

        // T090: cancellation is its own procedure with its own reason and its own
        // failure code — it shares neither the return-for-correction reason nor its
        // code, so the two decisions cannot be confused in a client or in a report.
        if (string.IsNullOrWhiteSpace(request.Reason))
            return Result.Failure(
                ErrorCodes.Assets.OperationNotCancellable, ErrorCategory.BusinessRule,
                "سبب الإلغاء مطلوب", nameof(CancelOperationCommand.Reason));

        var concurrency = AssetOperationConcurrency.Check(operation.RowVersion, request.RowVersion);
        if (concurrency is not null)
            return concurrency;

        if (operation.Status is not (AssetOperationStatus.Draft
            or AssetOperationStatus.Submitted
            or AssetOperationStatus.Approved))
        {
            return Result.Failure(
                ErrorCodes.Assets.OperationNotCancellable, ErrorCategory.BusinessRule,
                "لا يمكن إلغاء أمر في هذه الحالة", nameof(CancelOperationCommand.AssetOperationId));
        }

        // FR-013c: from Approved the discriminator is whether posting has begun, and
        // the answer is read from the outbox rather than from a duplicate flag on the
        // document. Any message in any state — queued, in flight, retrying, or
        // terminally failed — blocks cancellation. A terminally failed posting
        // therefore has no cancellation escape; re-drive or a reversal is the only
        // recovery, which is a deliberate consequence of the rule.
        if (operation.Status == AssetOperationStatus.Approved)
        {
            if (operation.ExecutedById.HasValue || operation.ExecutedAt.HasValue)
                return Result.Failure(
                    ErrorCodes.Assets.OperationPostingInProgress, ErrorCategory.BusinessRule,
                    "بدأ تنفيذ الأمر؛ لا يمكن إلغاؤه", nameof(CancelOperationCommand.AssetOperationId));

            // The event name is a constant and TypeName is written from it, so the
            // plain overload translates to SQL LIKE — the StringComparison overload
            // of Contains has no provider translation and would throw at runtime
            // against the real database.
            var postingStarted = await context.OutboxMessages
                .AnyAsync(m =>
                    m.AggregateId == operation.Id.ToString()
                    && m.TypeName.Contains(AssetOperationHistory.PostingRequestEventName),
                    ct);

            if (postingStarted)
                return Result.Failure(
                    ErrorCodes.Assets.OperationPostingInProgress, ErrorCategory.BusinessRule,
                    "بدأ تنفيذ الترحيل المحاسبي للأمر؛ لا يمكن إلغاؤه",
                    nameof(CancelOperationCommand.AssetOperationId));
        }

        // The cancellation decision is recorded in the decision history rather than in
        // new audit columns: data-model §3.1 fixes this table's column set, and a
        // duplicated decider/time pair here could disagree with the history row. The
        // status is read before it is overwritten so the snapshot states the real edge.
        var fromStatus = operation.Status;

        operation.Status = AssetOperationStatus.Cancelled;
        operation.Reason = request.Reason.Trim();

        // FR-039c: a cancelled registration releases its claim, so a settlement
        // abandoned before approval never burns the count line — another operation
        // can register it again (R09).
        await CountLineRegistrationClaim.ReleaseAsync(
            context, request.AssetOperationId, ct);

        context.ApprovalHistory.Add(new ERP_Government.Domain.Security.Entities.ApprovalHistory
        {
            DocumentType = AssetOperationHistory.DocumentType,
            DocumentId = operation.Id,
            ApprovalStep = 0,
            Action = ERP_Government.Domain.Security.Enums.ApprovalAction.Cancel,
            ApproverUserId = user.Id ?? 0,
            RequiredRole = AssetOperationPermissions.For(
                operation.OperationType, AssetOperationAction.Cancel),
            Decision = "Cancelled",
            DecisionAt = DateTimeOffset.UtcNow,
            Reason = operation.Reason,
            EvaluationSnapshot = System.Text.Json.JsonSerializer.Serialize(new
            {
                operation.OperationNumber,
                OperationType = operation.OperationType.ToString(),
                FromStatus = fromStatus.ToString(),
                ToStatus = AssetOperationStatus.Cancelled.ToString(),
                CancelledBy = user.Id,
                CancelledAt = DateTimeOffset.UtcNow
            }),
            Created = DateTimeOffset.UtcNow,
            CreatedBy = (user.Id ?? 0).ToString(),
            LastModified = DateTimeOffset.UtcNow,
            LastModifiedBy = (user.Id ?? 0).ToString()
        });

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

public class CancelOperationCommandValidator : AbstractValidator<CancelOperationCommand>
{
    public CancelOperationCommandValidator()
    {
        RuleFor(x => x.AssetOperationId)
            .GreaterThan(0).WithMessage("رقم أمر الأصل مطلوب");

        RuleFor(x => x.RowVersion)
            .NotEmpty().WithMessage("رقم الإصدار مطلوب للتحكم في التزامن");

        RuleFor(x => x.Reason)
            .NotEmpty().WithMessage("سبب الإلغاء مطلوب")
            .MaximumLength(1000).WithMessage("سبب الإلغاء يتجاوز 1000 حرف");
    }
}