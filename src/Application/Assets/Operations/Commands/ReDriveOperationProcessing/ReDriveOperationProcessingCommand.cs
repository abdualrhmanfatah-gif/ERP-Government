using ERP_Government.Application.Assets.Operations.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.Assets.Operations.Commands.ReDriveOperationProcessing;

/// <summary>
/// FR-014c, FR-014e: manual re-drive of exactly one failed posting stage.
/// </summary>
/// <remarks>
/// <para>
/// The caller names an operation and a stage/effect pair — never a message id. The
/// message is resolved on the server from that stage's own compound key (operation id
/// + request <c>TypeName</c>, or ledger source tuple → journal id + confirmation
/// <c>TypeName</c>), must match exactly once, and must be <c>Failed</c>; only that row
/// is then reset through the shared reset, which also clears the lease so the claim
/// query will pick the message up again (FR-014c, research D15).
/// </para>
/// <para>
/// A <c>Processed</c> request with a <c>Failed</c> confirmation re-drives the
/// confirmation only: the successful request is never re-run, the existing journal is
/// reused through its source tuple, and no second entry is created (FR-014h, research
/// D16/D20). Missing, ambiguous, or non-<c>Failed</c> matches are rejected.
/// </para>
/// </remarks>
[Authorize(Policy = PermissionCodes.AssetOperationsReDriveProcessing)]
public record ReDriveOperationProcessingCommand(
    int AssetOperationId,
    AssetProcessingStage Stage,
    AssetProcessingEffect Effect) : IRequest<Result>;

public class ReDriveOperationProcessingCommandHandler(
    IApplicationDbContext context,
    IAssetOperationPostingMessage postingMessage) : IRequestHandler<ReDriveOperationProcessingCommand, Result>
{
    public async Task<Result> Handle(ReDriveOperationProcessingCommand request, CancellationToken ct)
    {
        var operation = await context.AssetOperations
            .AsNoTracking()
            .FirstOrDefaultAsync(o => o.Id == request.AssetOperationId, ct);

        if (operation is null)
            return Result.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.NotFound,
                "أمر الأصل غير موجود",
                nameof(ReDriveOperationProcessingCommand.AssetOperationId));

        // Scope: only an operation that posts to the ledger can have a posting stage.
        if (!operation.HasLedgerEffect())
            return Result.Failure(
                ErrorCodes.Assets.OutboxMessageNotFound, ErrorCategory.BusinessRule,
                "لا توجد معالجة ترحيل لهذه العملية؛ لا شيء يحتاج إعادة تشغيل",
                nameof(ReDriveOperationProcessingCommand.Effect));

        // The selector must name an effect this operation actually produces, so a
        // caller cannot address a stage another operation type would have.
        var requiredEffect = AssetProcessingEffects.FromJournalEntryType(operation.RequiredEffect());
        if (request.Effect != requiredEffect)
            return Result.Failure(
                ErrorCodes.Assets.OutboxMessageNotFound, ErrorCategory.BusinessRule,
                $"هذه العملية لا تنتج أثرًا ماليًا من نوع {request.Effect}",
                nameof(ReDriveOperationProcessingCommand.Effect));

        if (request.Stage == AssetProcessingStage.PostingRequest)
            return await ReDriveRequestAsync(operation.Id, ct);

        if (request.Stage == AssetProcessingStage.JournalConfirmation)
            return await ReDriveConfirmationAsync(operation.Id, requiredEffect, ct);

        return Result.Failure(
            ErrorCodes.Request.ValidationFailed, ErrorCategory.Validation,
            "مرحلة معالجة غير معروفة",
            nameof(ReDriveOperationProcessingCommand.Stage));
    }

    private async Task<Result> ReDriveRequestAsync(int operationId, CancellationToken ct)
    {
        var resolution = await postingMessage.ResolveRequestAsync(operationId, ct);

        if (resolution.IsAmbiguous)
            return Result.Failure(
                ErrorCodes.Assets.OutboxMessageAmbiguous, ErrorCategory.BusinessRule,
                $"توجد {resolution.MatchCount} رسائل لطلب الترحيل لهذه العملية؛ لا يمكن تحديد أيها");

        if (resolution.Status is null)
            return Result.Failure(
                ErrorCodes.Assets.OutboxMessageNotFound, ErrorCategory.BusinessRule,
                "لا توجد رسالة طلب ترحيل لهذه العملية لإعادة تشغيلها");

        if (resolution.Status.State != AssetProcessingState.NeedsIntervention)
            return Result.Failure(
                ErrorCodes.Assets.OperationNotBlocked, ErrorCategory.BusinessRule,
                "رسالة طلب الترحيل ليست في حالة فشل؛ لا حاجة لإعادة التشغيل");

        if (resolution.Status.OutboxMessageId is not int messageId)
            return Result.Failure(
                ErrorCodes.Assets.OutboxMessageNotFound, ErrorCategory.BusinessRule,
                "تعذّر تحديد رسالة طلب الترحيل لإعادة تشغيلها");

        return await postingMessage.ResetFailedMessageAsync(messageId, ct);
    }

    private async Task<Result> ReDriveConfirmationAsync(int operationId, AssetProcessingEffect effect, CancellationToken ct)
    {
        var resolutions = await postingMessage.ResolveConfirmationsAsync(
            operationId, [effect], ct);
        var resolution = resolutions.SingleOrDefault();

        if (resolution is null)
            return Result.Failure(
                ErrorCodes.Assets.OutboxMessageNotFound, ErrorCategory.BusinessRule,
                "لا توجد مرحلة تأكيد لهذه العملية");

        if (resolution.IsAmbiguous)
            return Result.Failure(
                resolution.ErrorCode ?? ErrorCodes.Assets.OutboxMessageAmbiguous,
                ErrorCategory.BusinessRule,
                resolution.ErrorMessage ?? "توجد رسائل تأكيد متعددة لهذه العملية؛ لا يمكن تحديد أيها");

        if (resolution.Status is null)
            return Result.Failure(
                ErrorCodes.Assets.OutboxMessageNotFound, ErrorCategory.BusinessRule,
                "لا توجد رسالة تأكيد مطابقة وحيدة لهذه العملية لإعادة تشغيلها");

        if (resolution.Status.State != AssetProcessingState.NeedsIntervention)
            return Result.Failure(
                ErrorCodes.Assets.OperationNotBlocked, ErrorCategory.BusinessRule,
                "رسالة التأكيد ليست في حالة فشل؛ لا حاجة لإعادة تشغيلها");

        if (resolution.Status.OutboxMessageId is not int messageId)
            return Result.Failure(
                ErrorCodes.Assets.OutboxMessageNotFound, ErrorCategory.BusinessRule,
                "تعذّر تحديد رسالة التأكيد لإعادة تشغيلها");

        // Only this confirmation is reset. The Processed request stays Processed and
        // the committed journal is reused, so no second entry can appear (FR-014h).
        return await postingMessage.ResetFailedMessageAsync(messageId, ct);
    }
}

public class ReDriveOperationProcessingCommandValidator : AbstractValidator<ReDriveOperationProcessingCommand>
{
    public ReDriveOperationProcessingCommandValidator()
    {
        RuleFor(x => x.AssetOperationId)
            .GreaterThan(0).WithMessage("رقم أمر الأصل مطلوب");

        RuleFor(x => x.Stage)
            .IsInEnum().WithMessage("مرحلة المعالجة المحددة غير صحيحة");

        RuleFor(x => x.Effect)
            .IsInEnum().WithMessage("الأثر المالي المحدد غير صحيح");
    }
}
