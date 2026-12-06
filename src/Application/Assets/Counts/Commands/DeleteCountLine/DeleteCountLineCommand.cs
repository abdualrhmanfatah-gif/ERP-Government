using ERP_Government.Application.Assets.Counts.Common;
using ERP_Government.Application.Assets.Operations.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.Assets.Counts.Commands.DeleteCountLine;

/// <summary>
/// FR-039e: removes a line the count has not completed with, so a mistaken entry is
/// corrected inside the document — and a completed count is never edited.
/// </summary>
[Authorize(Policy = PermissionCodes.AssetCountsPrepare)]
public record DeleteCountLineCommand(
    int AssetOperationId,
    int LineId,
    byte[] RowVersion) : IRequest<Result>;

public class DeleteCountLineCommandHandler(
    IApplicationDbContext context) : IRequestHandler<DeleteCountLineCommand, Result>
{
    public async Task<Result> Handle(DeleteCountLineCommand request, CancellationToken ct)
    {
        var loaded = await CountGuard.LoadAsync(context, request.AssetOperationId, ct);
        if (loaded is null)
            return CountGuard.NotFound();

        if (CountGuard.EnsureEditable(loaded) is { } frozen)
            return frozen;

        var line = await context.AssetCountLines
            .FirstOrDefaultAsync(
                l => l.Id == request.LineId && l.AssetOperationId == request.AssetOperationId, ct);

        if (line is null)
            return Result.Failure(
                ErrorCodes.Assets.CountLineNotFound, ErrorCategory.NotFound,
                "سطر الجرد غير موجود", nameof(DeleteCountLineCommand.LineId));

        if (AssetOperationConcurrency.Check(line.RowVersion, request.RowVersion) is { } conflict)
            return conflict;

        context.AssetCountLines.Remove(line);

        try
        {
            await context.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure(
                ErrorCodes.Request.ConcurrencyConflict, ErrorCategory.Conflict,
                "تم تعديل سطر الجرد من قبل مستخدم آخر؛ أعد التحميل ثم أعد المحاولة");
        }

        return Result.Success();
    }
}

public class DeleteCountLineCommandValidator : AbstractValidator<DeleteCountLineCommand>
{
    public DeleteCountLineCommandValidator()
    {
        RuleFor(x => x.AssetOperationId)
            .GreaterThan(0).WithMessage("رقم أمر الجرد مطلوب");

        RuleFor(x => x.LineId)
            .GreaterThan(0).WithMessage("رقم سطر الجرد مطلوب");

        RuleFor(x => x.RowVersion)
            .NotEmpty().WithMessage("إصدار السطر مطلوب للتحكم في التزامن");
    }
}
