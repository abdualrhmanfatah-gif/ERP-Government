using ERP_Government.Application.Assets.Transfers.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using FluentValidation;

namespace ERP_Government.Application.Assets.Transfers.Commands.ExecuteTransfer;

/// <summary>
/// FR-054, FR-055: the approved → completed edge of a transfer. The *from*
/// values are re-read from the card and must still match what the line froze
/// (FR-054); a destination the caller named empty clears that assignment while
/// an omitted one materialised as the card's own value and therefore leaves it
/// alone. A line that would end where it started is not an administrative
/// custody change (FR-055), and nothing about money is touched (contracts §5).
/// </summary>
[Authorize(Policy = PermissionCodes.AssetTransfersExecute)]
public record ExecuteTransferCommand(int AssetOperationId) : IRequest<Result>;

public class ExecuteTransferCommandHandler(
    IApplicationDbContext context,
    IUser user) : IRequestHandler<ExecuteTransferCommand, Result>
{
    public async Task<Result> Handle(ExecuteTransferCommand request, CancellationToken ct)
    {
        var operation = await context.AssetOperations
            .FirstOrDefaultAsync(o => o.Id == request.AssetOperationId, ct);
        if (operation is null || operation.OperationType != AssetOperationType.Transfer)
            return Result.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.NotFound,
                "عملية النقل غير موجودة.", nameof(ExecuteTransferCommand.AssetOperationId));

        if (operation.Status == AssetOperationStatus.Cancelled)
            return Result.Failure(
                ErrorCodes.Assets.OperationCancelled, ErrorCategory.BusinessRule,
                "عملية النقل ملغاة ولا يمكن تنفيذها.", nameof(ExecuteTransferCommand.AssetOperationId));

        if (operation.Status == AssetOperationStatus.Completed)
            return Result.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.Conflict,
                "نُفّذت عملية النقل مسبقًا.", nameof(ExecuteTransferCommand.AssetOperationId));

        if (operation.Status != AssetOperationStatus.Approved)
            return Result.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.BusinessRule,
                "لا يُنفَّذ ما لم يكن معتمدًا.", nameof(ExecuteTransferCommand.AssetOperationId));

        var header = await context.AssetTransfers
            .FirstOrDefaultAsync(h => h.AssetOperationId == operation.Id, ct);
        if (header is null)
            return Result.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.BusinessRule,
                "رأس النقل غير موجود لهذه العملية.", nameof(ExecuteTransferCommand.AssetOperationId));

        var lines = await context.AssetTransferLines
            .Where(l => l.AssetOperationId == operation.Id)
            .Include(l => l.Asset)
            .OrderBy(l => l.LineNumber)
            .ToListAsync(ct);
        if (lines.Count == 0)
            return Result.Failure(
                ErrorCodes.Assets.OperationHasNoLines, ErrorCategory.BusinessRule,
                "لا يمكن تنفيذ نقل دون أسطر.", nameof(ExecuteTransferCommand.AssetOperationId));

        foreach (var line in lines)
        {
            if (line.Asset is null)
                return Result.Failure(
                    ErrorCodes.Assets.AssetNotFound, ErrorCategory.NotFound,
                    $"الأصل في السطر {line.LineNumber} غير موجود.",
                    nameof(ExecuteTransferCommand.AssetOperationId));

            // FR-054: the card may have moved since the draft was written; if it
            // has, the frozen *from* values describe an asset that no longer is.
            if (line.FromLocationId != line.Asset.LocationId
                || line.FromEmployeeId != line.Asset.EmployeeId
                || line.FromDepartmentId != line.Asset.DepartmentId)
                return Result.Failure(
                    ErrorCodes.Assets.TransferSourceStateMismatch, ErrorCategory.BusinessRule,
                    $"بيانات المصدر في السطر {line.LineNumber} لا تطابق حالة الأصل الحالية.",
                    nameof(ExecuteTransferCommand.AssetOperationId));

            // FR-055: a line that ends where it started changes no custody, so
            // there is no administrative change to record — re-checked from the
            // stored rows, not only when the draft was written.
            if (!TransferLineFactory.ChangesAnyDimension(
                    line.FromLocationId, line.FromEmployeeId, line.FromDepartmentId,
                    line.ToLocationId, line.ToEmployeeId, line.ToDepartmentId))
                return Result.Failure(
                    ErrorCodes.Assets.TransferNotAnAdministrativeCustodyChange,
                    ErrorCategory.BusinessRule,
                    $"السطر {line.LineNumber} لا يغيّر أي بُعد من أبعاد العهدة.",
                    nameof(ExecuteTransferCommand.AssetOperationId));

            line.Asset.LocationId = line.ToLocationId;
            line.Asset.EmployeeId = line.ToEmployeeId;
            line.Asset.DepartmentId = line.ToDepartmentId;
            line.OccurredAt = DateTimeOffset.UtcNow;
        }

        operation.ExecutedById = user.Id;
        operation.ExecutedAt = DateTimeOffset.UtcNow;

        // A transfer moves no money, so nothing waits for the ledger: it
        // completes here (FR-014a, FR-055).
        operation.Status = AssetOperationStatus.Completed;

        try
        {
            await context.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure(
                ErrorCodes.Request.ConcurrencyConflict, ErrorCategory.Conflict,
                "تعذّر تنفيذ عملية النقل بسبب تعديل متزامن.");
        }

        return Result.Success();
    }
}

public class ExecuteTransferCommandValidator : AbstractValidator<ExecuteTransferCommand>
{
    public ExecuteTransferCommandValidator()
    {
        RuleFor(x => x.AssetOperationId)
            .GreaterThan(0).WithMessage("يجب تحديد عملية النقل.");
    }
}
