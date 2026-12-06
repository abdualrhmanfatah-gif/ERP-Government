using ERP_Government.Application.Assets.Counts.Common;
using ERP_Government.Application.Assets.Operations.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Enums;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.Assets.Counts.Commands.CompleteCount;

/// <summary>
/// FR-039f, FR-084a: completes a count only when a review is recorded on its header,
/// then freezes the document (FR-039e).
/// </summary>
/// <remarks>
/// Completion is the only count use case that changes the status: it happens while the
/// count is <c>Approved</c>, refuses an unreviewed count without moving it, and records
/// the observation only — the count has no ledger effect and changes no custody
/// (FR-090).
/// </remarks>
[Authorize(Policy = PermissionCodes.AssetCountsExecute)]
public record CompleteCountCommand(
    int AssetOperationId,
    byte[] RowVersion) : IRequest<Result>;

public class CompleteCountCommandHandler(
    IApplicationDbContext context,
    IIdentityService identityService,
    IUser user) : IRequestHandler<CompleteCountCommand, Result>
{
    public async Task<Result> Handle(CompleteCountCommand request, CancellationToken ct)
    {
        var loaded = await CountGuard.LoadAsync(context, request.AssetOperationId, ct);
        if (loaded is null)
            return CountGuard.NotFound();

        var authorized = await AssetOperationAuthorization.EnsureAsync(
            identityService, user, loaded.Operation, AssetOperationAction.Execute);
        if (!authorized.Succeeded)
            return authorized;

        if (AssetOperationConcurrency.Check(loaded.Operation.RowVersion, request.RowVersion) is { } conflict)
            return conflict;

        if (CountGuard.EnsureApproved(loaded) is { } notApproved)
            return notApproved;

        // FR-039f: the review must be documented first; the count stays Approved.
        if (loaded.Count.ReviewedAt is null || loaded.Count.ReviewedById is null)
            return Result.Failure(
                ErrorCodes.Assets.CountReviewRequired, ErrorCategory.BusinessRule,
                "لا يمكن إكمال الجرد قبل توثيق مراجعته",
                nameof(CompleteCountCommand.AssetOperationId));

        var unexamined = await context.AssetCountLines.AnyAsync(
            l => l.AssetOperationId == request.AssetOperationId
                 && l.FoundState == AssetCountFoundState.NotExamined, ct);

        if (unexamined)
            return Result.Failure(
                ErrorCodes.Assets.CountHasUncountedLines, ErrorCategory.BusinessRule,
                "يوجد في الجرد أسطر لم تُفحص؛ أكمل فحص جميع السطور قبل الإكمال",
                nameof(CompleteCountCommand.AssetOperationId));

        var now = DateTimeOffset.UtcNow;

        loaded.Operation.ExecutedById = user.Id;
        loaded.Operation.ExecutedAt = now;
        loaded.Operation.Status = AssetOperationStatus.Completed;
        loaded.Count.CompletedAt = now;

        try
        {
            await context.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure(
                ErrorCodes.Request.ConcurrencyConflict, ErrorCategory.Conflict,
                "تم تعديل أمر الجرد من قبل مستخدم آخر؛ أعد التحميل ثم أعد المحاولة");
        }

        return Result.Success();
    }
}

public class CompleteCountCommandValidator : AbstractValidator<CompleteCountCommand>
{
    public CompleteCountCommandValidator()
    {
        RuleFor(x => x.AssetOperationId)
            .GreaterThan(0).WithMessage("رقم أمر الجرد مطلوب");

        RuleFor(x => x.RowVersion)
            .NotEmpty().WithMessage("رقم الإصدار مطلوب للتحكم في التزامن");
    }
}
