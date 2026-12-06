using ERP_Government.Application.Assets.Operations.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.Assets.Operations.Commands.ExecuteOperation;

/// <summary>
/// FR-013, FR-013d, FR-014a: the approved → completed edge.
/// </summary>
/// <remarks>
/// <para>
/// The shared command does <em>not</em> flip the status. A financially-effecting
/// operation stays <c>Approved</c> until its ledger effect is confirmed, and only
/// then does it become <c>Completed</c> — otherwise a document would claim
/// completion while its entry was still queued, retrying, or failed (FR-014a).
/// </para>
/// <para>
/// A non-financial type (a transfer or a count changes no money) completes here,
/// because there is nothing to confirm.
/// </para>
/// </remarks>
[Authorize]
public record ExecuteOperationCommand(
    int AssetOperationId,
    byte[] RowVersion) : IRequest<Result>;

public class ExecuteOperationCommandHandler(
    IApplicationDbContext context,
    IIdentityService identityService,
    IUser user) : IRequestHandler<ExecuteOperationCommand, Result>
{
    public async Task<Result> Handle(ExecuteOperationCommand request, CancellationToken ct)
    {
        var operation = await context.AssetOperations
            .FirstOrDefaultAsync(o => o.Id == request.AssetOperationId, ct);

        if (operation is null)
            return Result.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.NotFound,
                "أمر الأصل غير موجود", nameof(ExecuteOperationCommand.AssetOperationId));

        var authorized = await AssetOperationAuthorization.EnsureAsync(
            identityService, user, operation, AssetOperationAction.Execute);
        if (!authorized.Succeeded)
            return authorized;

        var concurrency = AssetOperationConcurrency.Check(operation.RowVersion, request.RowVersion);
        if (concurrency is not null)
            return concurrency;

        // Cancelled is terminal, so it can never reach Completed from here
        // (FR-013d). The same check runs again inside the entry-writing
        // transaction, which is what actually settles the cancel/posting race.
        if (operation.Status == AssetOperationStatus.Cancelled)
            return Result.Failure(
                ErrorCodes.Assets.OperationCancelled, ErrorCategory.BusinessRule,
                "أمر الأصل ملغى ولا يمكن تنفيذه", nameof(ExecuteOperationCommand.AssetOperationId));

        if (operation.Status != AssetOperationStatus.Approved)
            return Result.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.BusinessRule,
                "لا يمكن تنفيذ أمر إلا إذا كان معتمداً", nameof(ExecuteOperationCommand.AssetOperationId));

        // FR-020: an operation that works on lines cannot be executed without them.
        if (RequiresLines(operation.OperationType) && !await HasLinesAsync(context, operation.Id, ct))
            return Result.Failure(
                ErrorCodes.Assets.OperationHasNoLines, ErrorCategory.BusinessRule,
                "لا يمكن تنفيذ أمر بدون سطور", nameof(ExecuteOperationCommand.AssetOperationId));

        // FR-102 (R13): a backdated execution must not silently contradict a live
        // later effect on the same asset — the later correction is handled first.
        if (await OperationPeriodGuard.EnsureNoConflictingLaterOperationAsync(
                context, operation, ct) is { } conflict)
            return conflict;

        operation.ExecutedById = user.Id;
        operation.ExecutedAt = DateTimeOffset.UtcNow;

        if (operation.HasLedgerEffect())
        {
            // The domain effect and its event are written in this transaction; the
            // outbox interceptor serialises the event during SavingChanges, so the
            // status stays Approved until the confirmation handler flips it
            // (FR-014a, FR-014h).
            operation.RequestPostingAttempt();
        }
        else
        {
            operation.Status = AssetOperationStatus.Completed;
        }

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

    internal static bool RequiresLines(AssetOperationType operationType) => operationType != AssetOperationType.Count;

    internal static async Task<bool> HasLinesAsync(
        IApplicationDbContext context, int operationId, CancellationToken ct) =>
        await context.AssetReceiptLines.AnyAsync(l => l.AssetOperationId == operationId, ct);
}

public class ExecuteOperationCommandValidator : AbstractValidator<ExecuteOperationCommand>
{
    public ExecuteOperationCommandValidator()
    {
        RuleFor(x => x.AssetOperationId)
            .GreaterThan(0).WithMessage("رقم أمر الأصل مطلوب");

        RuleFor(x => x.RowVersion)
            .NotEmpty().WithMessage("رقم الإصدار مطلوب للتحكم في التزامن");
    }
}