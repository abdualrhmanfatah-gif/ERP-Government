using ERP_Government.Application.Assets.Counts.Common;
using ERP_Government.Application.Assets.Operations.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.Assets.Counts.Commands.UpdateCountLine;

/// <summary>
/// FR-039e, FR-085, FR-089: records an observation on the line that already exists,
/// under the line's own concurrency token, and freezes the document at completion.
/// </summary>
[Authorize(Policy = PermissionCodes.AssetCountsPrepare)]
public record UpdateCountLineCommand(
    int AssetOperationId,
    int LineId,
    byte[] RowVersion,
    string? UnregisteredDescription,
    string? ObservedSerialNumber,
    int? PhysicalLocationId,
    int? PhysicalEmployeeId,
    int? PhysicalDepartmentId,
    AssetCondition? PhysicalCondition,
    AssetCountFoundState FoundState,
    string? DiscrepancyNotes) : IRequest<Result>;

public class UpdateCountLineCommandHandler(
    IApplicationDbContext context,
    IUser user) : IRequestHandler<UpdateCountLineCommand, Result>
{
    public async Task<Result> Handle(UpdateCountLineCommand request, CancellationToken ct)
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
                "سطر الجرد غير موجود", nameof(UpdateCountLineCommand.LineId));

        if (AssetOperationConcurrency.Check(line.RowVersion, request.RowVersion) is { } conflict)
            return conflict;

        var observation = await CountObservation.ValidateAsync(
            context, line.AssetId, request.UnregisteredDescription,
            request.PhysicalLocationId, ct);

        if (observation is not null)
            return observation;

        // The system snapshot is the count's own pinned copy: the comparison is
        // recomputed against it, never against the card as it stands now (FR-085).
        var system = new CountObservation.SystemSnapshot(
            line.SystemLocationId, line.SystemEmployeeId, line.SystemDepartmentId, line.SystemCondition);

        line.UnregisteredDescription = line.AssetId is null ? request.UnregisteredDescription : null;
        line.ObservedSerialNumber = request.ObservedSerialNumber;
        line.PhysicalLocationId = request.PhysicalLocationId;
        line.PhysicalEmployeeId = request.PhysicalEmployeeId;
        line.PhysicalDepartmentId = request.PhysicalDepartmentId;
        line.PhysicalCondition = request.PhysicalCondition;
        line.FoundState = request.FoundState;
        line.IsMatch = CountObservation.Match(
            line.AssetId, request.FoundState, system,
            request.PhysicalLocationId, request.PhysicalEmployeeId,
            request.PhysicalDepartmentId, request.PhysicalCondition);
        line.DiscrepancyNotes = request.DiscrepancyNotes;
        line.CountedById = user.Id;
        line.CountedAt = DateTimeOffset.UtcNow;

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

public class UpdateCountLineCommandValidator : AbstractValidator<UpdateCountLineCommand>
{
    public UpdateCountLineCommandValidator()
    {
        RuleFor(x => x.AssetOperationId)
            .GreaterThan(0).WithMessage("رقم أمر الجرد مطلوب");

        RuleFor(x => x.LineId)
            .GreaterThan(0).WithMessage("رقم سطر الجرد مطلوب");

        RuleFor(x => x.RowVersion)
            .NotEmpty().WithMessage("إصدار السطر مطلوب للتحكم في التزامن");

        RuleFor(x => x.UnregisteredDescription)
            .MaximumLength(500).WithMessage("وصف الموجود لا يتجاوز 500 حرف");

        RuleFor(x => x.ObservedSerialNumber)
            .MaximumLength(100).WithMessage("الرقم التسلسلي لا يتجاوز 100 حرف");

        RuleFor(x => x.DiscrepancyNotes)
            .MaximumLength(2000).WithMessage("ملاحظات الفروقات لا تتجاوز 2000 حرف");

        RuleFor(x => x.FoundState)
            .IsInEnum().WithMessage("نتيجة الفحص غير صالحة");
    }
}
