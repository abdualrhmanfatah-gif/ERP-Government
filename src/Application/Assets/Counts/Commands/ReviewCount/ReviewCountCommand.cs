using ERP_Government.Application.Assets.Counts.Common;
using ERP_Government.Application.Assets.Operations.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.Assets.Counts.Commands.ReviewCount;

/// <summary>
/// FR-084a, FR-039f: documents the reviewer and the review time on the header while
/// the count stays <c>Approved</c> — a review is a use case, not a document state, and
/// it must precede completion.
/// </summary>
[Authorize(Policy = PermissionCodes.AssetCountsReview)]
public record ReviewCountCommand(
    int AssetOperationId,
    byte[] RowVersion) : IRequest<Result>;

public class ReviewCountCommandHandler(
    IApplicationDbContext context,
    IUser user) : IRequestHandler<ReviewCountCommand, Result>
{
    public async Task<Result> Handle(ReviewCountCommand request, CancellationToken ct)
    {
        var loaded = await CountGuard.LoadAsync(context, request.AssetOperationId, ct);
        if (loaded is null)
            return CountGuard.NotFound();

        if (AssetOperationConcurrency.Check(loaded.Operation.RowVersion, request.RowVersion) is { } conflict)
            return conflict;

        if (CountGuard.EnsureApproved(loaded) is { } notApproved)
            return notApproved;

        if (loaded.Count.ReviewedAt is not null)
            return Result.Failure(
                ErrorCodes.Assets.CountAlreadyReviewed, ErrorCategory.BusinessRule,
                "وثّقت مراجعة هذا الجرد من قبل");

        loaded.Count.ReviewedById = user.Id;
        loaded.Count.ReviewedAt = DateTimeOffset.UtcNow;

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

public class ReviewCountCommandValidator : AbstractValidator<ReviewCountCommand>
{
    public ReviewCountCommandValidator()
    {
        RuleFor(x => x.AssetOperationId)
            .GreaterThan(0).WithMessage("رقم أمر الجرد مطلوب");

        RuleFor(x => x.RowVersion)
            .NotEmpty().WithMessage("رقم الإصدار مطلوب للتحكم في التزامن");
    }
}
