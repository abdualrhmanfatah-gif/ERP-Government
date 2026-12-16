using ERP_Government.Application.Assets.Operations.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Security.Entities;
using ERP_Government.Domain.Security.Enums;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.Assets.Operations.Commands.SubmitOperation;

/// <summary>
/// FR-013: <c>Draft → Submitted</c>.
/// </summary>
/// <remarks>
/// The bare <c>[Authorize]</c> requires an authenticated caller; the concrete
/// <c>{Type}.Submit</c> permission depends on the loaded operation's type, so it is
/// enforced by <see cref="AssetOperationAuthorization.EnsureAsync"/> instead of by a
/// fixed policy (FR-111).
/// </remarks>
[Authorize]
public record SubmitOperationCommand(
    int AssetOperationId,
    byte[] RowVersion) : IRequest<Result>;

public class SubmitOperationCommandHandler(
    IApplicationDbContext context,
    IIdentityService identityService,
    IUser user) : IRequestHandler<SubmitOperationCommand, Result>
{
    public async Task<Result> Handle(SubmitOperationCommand request, CancellationToken ct)
    {
        var operation = await context.AssetOperations
            .FirstOrDefaultAsync(o => o.Id == request.AssetOperationId, ct);

        if (operation is null)
            return Result.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.NotFound,
                "أمر الأصل غير موجود", nameof(SubmitOperationCommand.AssetOperationId));

        var authorized = await AssetOperationAuthorization.EnsureAsync(
            identityService, user, operation, AssetOperationAction.Submit);
        if (!authorized.Succeeded)
            return authorized;

        // Re-read under RowVersion so a concurrent decision wins rather than being
        // overwritten by a stale in-memory status (FR-013).
        var concurrency = AssetOperationConcurrency.Check(operation.RowVersion, request.RowVersion);
        if (concurrency is not null)
            return concurrency;

        if (operation.Status != AssetOperationStatus.Draft)
            return Result.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.BusinessRule,
                "لا يمكن إرسال أمر إلا إذا كان في حالة المسودة", nameof(SubmitOperationCommand.AssetOperationId));

        // FR-020: an operation that works on lines cannot start without them.
        if (RequiresLines(operation.OperationType) && !await HasLinesAsync(context, operation.Id, ct))
            return Result.Failure(
                ErrorCodes.Assets.OperationHasNoLines, ErrorCategory.BusinessRule,
                "لا يمكن إرسال أمر بدون سطور", nameof(SubmitOperationCommand.AssetOperationId));

        // FR-019: whatever links this operation already carries, it may neither be its
        // own source nor its own reversal, and it may not close a ring through any
        // number of other rows. The gate is the server, not the client (FR-108).
        var graph = await OperationGraphValidator.ValidateLinksAsync(
            context, operation.Id, operation.SourceOperationId, operation.ReversalOfOperationId, ct);
        if (graph is not null)
            return graph;

        // FR-022: one ordinary operation treats one asset once, so a document whose
        // lines repeat an asset is refused before it ever reaches an approver.
        var duplicate = await OperationInvariants.EnsureNoDuplicateAssetsAsync(context, operation, ct);
        if (duplicate is not null)
            return duplicate;

        if (user.Id is not int currentUserId)
            return Result.Failure(
                ErrorCodes.Request.Forbidden, ErrorCategory.Authorization,
                "المستخدم الحالي غير معروف");

        // FR-013b gives the row the cycle it opens, so a resubmission is a new
        // cycle rather than a continuation of the last one.
        var cycle = await context.ApprovalHistory
            .CountAsync(h =>
                h.DocumentType == AssetOperationHistory.DocumentType
                && h.DocumentId == operation.Id
                && h.Action == ApprovalAction.Submit, ct);

        var requiredRole = AssetOperationPermissions.For(
            operation.OperationType, AssetOperationAction.Submit);

        operation.Status = AssetOperationStatus.Submitted;
        context.ApprovalHistory.Add(new ApprovalHistory
        {
            DocumentType = AssetOperationHistory.DocumentType,
            DocumentId = operation.Id,
            ApprovalStep = cycle + 1,
            Action = ApprovalAction.Submit,
            ApproverUserId = currentUserId,
            RequiredRole = requiredRole,
            Decision = "Submitted",
            DecisionAt = DateTimeOffset.UtcNow,
            EvaluationSnapshot = System.Text.Json.JsonSerializer.Serialize(new[]
            {
                new { Sequence = 1, RequiredRole = requiredRole, ApproverRoleId = (int?)null }
            }),
            Created = DateTimeOffset.UtcNow,
            CreatedBy = currentUserId.ToString(),
            LastModified = DateTimeOffset.UtcNow,
            LastModifiedBy = currentUserId.ToString()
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

    /// <summary>
    /// A count freezes its scope after approval, so it is legitimately empty at
    /// submit time; every other type carries content — a line table, or for a
    /// cost addition the header row itself (FR-020).
    /// </summary>
    internal static bool RequiresLines(AssetOperationType operationType) => operationType != AssetOperationType.Count;

    /// <summary>
    /// Line existence is asked of whichever line tables exist today. Each story
    /// extends this when it adds its own table, so the check cannot silently pass
    /// for a type whose lines exist.
    /// </summary>
    internal static async Task<bool> HasLinesAsync(
        IApplicationDbContext context, int operationId, CancellationToken ct) =>
        await context.AssetReceiptLines.AnyAsync(l => l.AssetOperationId == operationId, ct)
        || await context.AssetRegistrationLines.AnyAsync(l => l.AssetOperationId == operationId, ct)
        || await context.AssetDepreciationLines.AnyAsync(l => l.AssetOperationId == operationId, ct)
        || await context.AssetTransferLines.AnyAsync(l => l.AssetOperationId == operationId, ct)
        || await context.AssetRevaluationLines.AnyAsync(l => l.AssetOperationId == operationId, ct)
        || await context.AssetImpairmentLines.AnyAsync(l => l.AssetOperationId == operationId, ct)
        || await context.AssetDisposalLines.AnyAsync(l => l.AssetOperationId == operationId, ct)
        || await context.AssetCountLines.AnyAsync(l => l.AssetOperationId == operationId, ct)
        // إضافة التكلفة (DEP-043): المستند بلا سطور، فالرأس هو محتواه.
        || await context.AssetCostAdditions.AnyAsync(h => h.AssetOperationId == operationId, ct);
}

public class SubmitOperationCommandValidator : AbstractValidator<SubmitOperationCommand>
{
    public SubmitOperationCommandValidator()
    {
        RuleFor(x => x.AssetOperationId)
            .GreaterThan(0).WithMessage("رقم أمر الأصل مطلوب");

        RuleFor(x => x.RowVersion)
            .NotEmpty().WithMessage("رقم الإصدار مطلوب للتحكم في التزامن");
    }
}