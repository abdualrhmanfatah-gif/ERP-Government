using ERP_Government.Application.Assets.Operations.Common;
using ERP_Government.Application.Assets.Transfers.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;

namespace ERP_Government.Application.Assets.Transfers.Commands.UpdateTransfer;

/// <summary>
/// FR-052, FR-053: rewrites a draft transfer wholesale — the document has no
/// partial line edits, so the caller sends the whole set again and the lines
/// are replaced. Only a draft is editable, and a stale token loses to the
/// winner (FR-013).
/// </summary>
[Authorize(Policy = PermissionCodes.AssetTransfersPrepare)]
public record UpdateTransferCommand(
    int AssetOperationId,
    IReadOnlyList<TransferLineInput> Lines,
    byte[] RowVersion,
    DateOnly? OperationDate = null,
    string? Reason = null,
    string? Notes = null) : IRequest<Result<UpdateTransferResult>>;

/// <summary>The edited header's operation identity and fresh concurrency token.</summary>
public record UpdateTransferResult(int AssetOperationId, byte[] RowVersion);

public class UpdateTransferCommandHandler(
    IApplicationDbContext context) : IRequestHandler<UpdateTransferCommand, Result<UpdateTransferResult>>
{
    public async Task<Result<UpdateTransferResult>> Handle(
        UpdateTransferCommand request, CancellationToken ct)
    {
        var operation = await context.AssetOperations
            .FirstOrDefaultAsync(o => o.Id == request.AssetOperationId, ct);
        if (operation is null || operation.OperationType != AssetOperationType.Transfer)
            return Result<UpdateTransferResult>.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.NotFound,
                "عملية النقل غير موجودة.", nameof(UpdateTransferCommand.AssetOperationId));

        var concurrency = AssetOperationConcurrency.Check(operation.RowVersion, request.RowVersion);
        if (concurrency is not null)
            return Result<UpdateTransferResult>.Failure(
                concurrency.Code!, concurrency.Category!.Value, concurrency.Message!, concurrency.Target);

        if (operation.Status != AssetOperationStatus.Draft)
            return Result<UpdateTransferResult>.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.BusinessRule,
                "لا تُعدَّل أسطر النقل إلا قبل إرسالها للاعتماد.",
                nameof(UpdateTransferCommand.AssetOperationId));

        var header = await context.AssetTransfers
            .FirstOrDefaultAsync(h => h.AssetOperationId == operation.Id, ct);
        if (header is null)
            return Result<UpdateTransferResult>.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.BusinessRule,
                "رأس النقل غير موجود لهذه العملية.", nameof(UpdateTransferCommand.AssetOperationId));

        var draft = await TransferDraft.BuildLinesAsync(
            context, operation.Id, request.Lines,
            nameof(UpdateTransferCommand.Lines), ct);
        if (!draft.Succeeded)
            return Result<UpdateTransferResult>.Failure(
                draft.Code!, draft.Category!.Value, draft.Message!, draft.Target);

        if (request.OperationDate is { } operationDate)
            operation.OperationDate = operationDate;

        // Null means "leave it as it is"; a blank value clears it.
        if (request.Reason is not null)
            operation.Reason = string.IsNullOrWhiteSpace(request.Reason) ? null : request.Reason.Trim();
        if (request.Notes is not null)
            operation.Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim();

        var existing = await context.AssetTransferLines
            .Where(l => l.AssetOperationId == operation.Id)
            .ToListAsync(ct);
        context.AssetTransferLines.RemoveRange(existing);

        foreach (var line in draft.Value!)
            context.AssetTransferLines.Add(line);

        try
        {
            await context.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result<UpdateTransferResult>.Failure(
                ErrorCodes.Request.ConcurrencyConflict, ErrorCategory.Conflict,
                "تعذّر حفظ عملية النقل بسبب تعديل متزامن.");
        }

        return Result<UpdateTransferResult>.Success(new UpdateTransferResult(
            operation.Id, operation.RowVersion));
    }
}

public class UpdateTransferCommandValidator : AbstractValidator<UpdateTransferCommand>
{
    public UpdateTransferCommandValidator()
    {
        RuleFor(x => x.AssetOperationId)
            .GreaterThan(0).WithMessage("يجب تحديد عملية النقل.");

        RuleFor(x => x.Lines)
            .NotEmpty().WithMessage("يجب تحديد أصل واحد على الأقل للنقل.");
    }
}
