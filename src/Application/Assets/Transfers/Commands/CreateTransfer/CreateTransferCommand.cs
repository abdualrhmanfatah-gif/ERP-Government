using ERP_Government.Application.Assets.Receipts.Common;
using ERP_Government.Application.Assets.Transfers.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Security;
using ERP_Government.Application.FinancialSettings.Common.Services;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;

namespace ERP_Government.Application.Assets.Transfers.Commands.CreateTransfer;

/// <summary>
/// FR-052, FR-053: opens a draft transfer over one or many assets in one
/// document. Every destination is expressed as omitted (keep), empty (clear),
/// or set (move), and a document that would change nothing is refused before it
/// exists (contracts §5).
/// </summary>
[Authorize(Policy = PermissionCodes.AssetTransfersPrepare)]
public record CreateTransferCommand(
    IReadOnlyList<TransferLineInput> Lines,
    DateOnly? OperationDate = null,
    string? Reason = null,
    string? Notes = null) : IRequest<Result<CreateTransferResult>>;

/// <summary>The created header's operation identity and concurrency token.</summary>
public record CreateTransferResult(int AssetOperationId, byte[] RowVersion);

public class CreateTransferCommandHandler(
    IApplicationDbContext context,
    IDocumentSequenceService sequence) : IRequestHandler<CreateTransferCommand, Result<CreateTransferResult>>
{
    public async Task<Result<CreateTransferResult>> Handle(
        CreateTransferCommand request, CancellationToken ct)
    {
        var operationDate = request.OperationDate ?? DateOnly.FromDateTime(DateTime.UtcNow);

        var operation = new AssetOperation
        {
            OperationNumber = await sequence.GenerateNextNumberAsync(
                ReceiptSourceTypes.AssetOperationDocumentType, ct),
            OperationType = AssetOperationType.Transfer,
            OperationDate = operationDate,
            Status = AssetOperationStatus.Draft,
            Reason = string.IsNullOrWhiteSpace(request.Reason) ? null : request.Reason.Trim(),
            Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim(),
            FiscalPeriodId = await context.FiscalPeriods
                .Where(p => p.StartDate <= operationDate && operationDate <= p.EndDate)
                .Select(p => (int?)p.Id)
                .FirstOrDefaultAsync(ct)
        };

        var draft = await TransferDraft.BuildLinesAsync(
            context, assetOperationId: 0, request.Lines,
            nameof(CreateTransferCommand.Lines), ct);
        if (!draft.Succeeded)
            return Result<CreateTransferResult>.Failure(
                draft.Code!, draft.Category!.Value, draft.Message!, draft.Target);

        // The operation and its header are one document: both land together, and
        // the lines follow once the header has a key (FR-052).
        var header = new AssetTransfer { AssetOperation = operation };
        context.AssetTransfers.Add(header);

        try
        {
            await context.SaveChangesAsync(ct);

            foreach (var line in draft.Value!)
            {
                line.AssetOperationId = header.AssetOperationId;
                context.AssetTransferLines.Add(line);
            }

            await context.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result<CreateTransferResult>.Failure(
                ErrorCodes.Request.ConcurrencyConflict, ErrorCategory.Conflict,
                "تعذّر حفظ عملية النقل بسبب تعديل متزامن.");
        }

        return Result<CreateTransferResult>.Success(new CreateTransferResult(
            operation.Id, operation.RowVersion));
    }
}

public class CreateTransferCommandValidator : AbstractValidator<CreateTransferCommand>
{
    public CreateTransferCommandValidator()
    {
        RuleFor(x => x.Lines)
            .NotEmpty().WithMessage("يجب تحديد أصل واحد على الأقل للنقل.");
    }
}
