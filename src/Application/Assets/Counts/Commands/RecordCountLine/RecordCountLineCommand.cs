using ERP_Government.Application.Assets.Counts.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.Assets.Counts.Commands.RecordCountLine;

/// <summary>
/// FR-085…FR-089: records one observation beside the system snapshot of the asset it
/// names — and, for an unregistered found item, beside no system data at all.
/// </summary>
/// <remarks>
/// The count observes; it never moves value or custody and never invents a system
/// record for a found item that has none (FR-087, FR-090). A registered asset may
/// appear at most once per count (FR-086), enforced here and by the filtered unique
/// index on <c>(AssetOperationId, AssetId)</c>.
/// </remarks>
[Authorize(Policy = PermissionCodes.AssetCountsPrepare)]
public record RecordCountLineCommand(
    int AssetOperationId,
    int? AssetId,
    string? UnregisteredDescription,
    string? ObservedSerialNumber,
    int? PhysicalLocationId,
    int? PhysicalEmployeeId,
    int? PhysicalDepartmentId,
    AssetCondition? PhysicalCondition,
    AssetCountFoundState FoundState,
    string? DiscrepancyNotes) : IRequest<Result>;

public class RecordCountLineCommandHandler(
    IApplicationDbContext context,
    IUser user) : IRequestHandler<RecordCountLineCommand, Result>
{
    public async Task<Result> Handle(RecordCountLineCommand request, CancellationToken ct)
    {
        var loaded = await CountGuard.LoadAsync(context, request.AssetOperationId, ct);
        if (loaded is null)
            return CountGuard.NotFound();

        if (CountGuard.EnsureEditable(loaded) is { } frozen)
            return frozen;

        var observation = await CountObservation.ValidateAsync(
            context, request.AssetId, request.UnregisteredDescription,
            request.PhysicalLocationId, ct);

        if (observation is not null)
            return observation;

        if (request.AssetId is int assetId
            && await context.AssetCountLines.AnyAsync(
                l => l.AssetOperationId == request.AssetOperationId && l.AssetId == assetId, ct))
        {
            return Result.Failure(
                ErrorCodes.Assets.CountAssetAlreadyCounted, ErrorCategory.BusinessRule,
                "أصل مسجَّل مُضاف إلى هذا الجرد من قبل؛ لا يُكرر الأصل في الجرد الواحد",
                nameof(RecordCountLineCommand.AssetId));
        }

        var snapshot = request.AssetId is int countedAssetId
            ? await CountObservation.SnapshotOfAsync(context, countedAssetId, ct)
            : CountObservation.EmptySnapshot;

        var lineNumber = await context.AssetCountLines
            .Where(l => l.AssetOperationId == request.AssetOperationId)
            .MaxAsync(l => (int?)l.LineNumber, ct) ?? 0;

        var line = new AssetCountLine
        {
            AssetOperationId = request.AssetOperationId,
            LineNumber = lineNumber + 1,
            AssetId = request.AssetId,
            UnregisteredDescription = request.AssetId is null ? request.UnregisteredDescription : null,
            ObservedSerialNumber = request.ObservedSerialNumber,
            SystemLocationId = snapshot.LocationId,
            SystemEmployeeId = snapshot.EmployeeId,
            SystemDepartmentId = snapshot.DepartmentId,
            SystemCondition = snapshot.Condition,
            PhysicalLocationId = request.PhysicalLocationId,
            PhysicalEmployeeId = request.PhysicalEmployeeId,
            PhysicalDepartmentId = request.PhysicalDepartmentId,
            PhysicalCondition = request.PhysicalCondition,
            FoundState = request.FoundState,
            IsMatch = CountObservation.Match(
                request.AssetId, request.FoundState, snapshot,
                request.PhysicalLocationId, request.PhysicalEmployeeId,
                request.PhysicalDepartmentId, request.PhysicalCondition),
            CountedById = user.Id,
            CountedAt = DateTimeOffset.UtcNow,
            DiscrepancyNotes = request.DiscrepancyNotes
        };

        context.AssetCountLines.Add(line);

        try
        {
            await context.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // The filtered unique index is the FR-086 backstop for two counters adding
            // the same asset at the same moment.
            return Result.Failure(
                ErrorCodes.Assets.CountAssetAlreadyCounted, ErrorCategory.Conflict,
                "أصل مسجَّل مُضاف إلى هذا الجرد من قبل؛ لا يُكرر الأصل في الجرد الواحد",
                nameof(RecordCountLineCommand.AssetId));
        }

        return Result.Success();
    }
}

public class RecordCountLineCommandValidator : AbstractValidator<RecordCountLineCommand>
{
    public RecordCountLineCommandValidator()
    {
        RuleFor(x => x.AssetOperationId)
            .GreaterThan(0).WithMessage("رقم أمر الجرد مطلوب");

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
