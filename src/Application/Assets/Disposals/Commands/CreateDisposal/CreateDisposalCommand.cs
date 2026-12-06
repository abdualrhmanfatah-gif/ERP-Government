using ERP_Government.Application.Assets.Disposals.Common;
using ERP_Government.Application.Assets.Receipts.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Application.FinancialSettings.Common.Services;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;

namespace ERP_Government.Application.Assets.Disposals.Commands.CreateDisposal;

/// <summary>
/// FR-056, FR-057: opens a draft disposal under a mandatory decision reference.
/// Every line is whole-asset (contracts §6), the proceeds inputs are checked as
/// they arrive, and the snapshot columns are placeholders until the executor
/// freezes them — the stored identity
/// <c>GainOrLoss = SaleProceedsBase − DisposalCostBase − BookValueAtDisposal</c>
/// holds at every moment because the placeholder book value is zero (FR-059).
/// </summary>
[Authorize(Policy = PermissionCodes.AssetDisposalsPrepare)]
public record CreateDisposalCommand(
    string DecisionReference,
    IReadOnlyList<DisposalLineInput>? Lines,
    DateOnly? OperationDate = null,
    string? Reason = null,
    string? Notes = null) : IRequest<Result<CreateDisposalResult>>;

/// <summary>The created header's operation identity and concurrency token.</summary>
public record CreateDisposalResult(int AssetOperationId, byte[] RowVersion);

public class CreateDisposalCommandHandler(
    IApplicationDbContext context,
    IDocumentSequenceService sequence) : IRequestHandler<CreateDisposalCommand, Result<CreateDisposalResult>>
{
    public async Task<Result<CreateDisposalResult>> Handle(
        CreateDisposalCommand request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.DecisionReference))
            return Result<CreateDisposalResult>.Failure(
                ErrorCodes.Assets.DisposalDecisionReferenceRequired, ErrorCategory.Validation,
                "مرجع قرار الاستبعاد إلزامي.", nameof(CreateDisposalCommand.DecisionReference));

        if (request.Lines is null || request.Lines.Count == 0)
            return Result<CreateDisposalResult>.Failure(
                ErrorCodes.Request.ValidationFailed, ErrorCategory.Validation,
                "لا يمكن إنشاء استبعاد دون أسطر.", nameof(CreateDisposalCommand.Lines));

        if (request.Lines.GroupBy(l => l.AssetId).Any(g => g.Count() > 1))
            return Result<CreateDisposalResult>.Failure(
                ErrorCodes.Request.ValidationFailed, ErrorCategory.Validation,
                "لا يمكن تكرار الأصل نفسه في الاستبعاد الواحد.", nameof(CreateDisposalCommand.Lines));

        var assetIds = request.Lines.Select(l => l.AssetId).Distinct().ToList();
        var assets = await context.Assets
            .Where(a => assetIds.Contains(a.Id))
            .Select(a => new { a.Id })
            .ToListAsync(ct);
        var knownAssets = assets.Select(a => a.Id).ToHashSet();
        var missingAsset = assetIds.FirstOrDefault(id => !knownAssets.Contains(id));
        if (missingAsset != 0)
            return Result<CreateDisposalResult>.Failure(
                ErrorCodes.Assets.AssetNotFound, ErrorCategory.NotFound,
                "الأصل غير موجود.", nameof(CreateDisposalCommand.Lines));

        for (var i = 0; i < request.Lines.Count; i++)
        {
            var line = request.Lines[i];

            if (DisposalRules.CheckProceeds(line, nameof(CreateDisposalCommand.Lines)) is { } failure)
                return Result<CreateDisposalResult>.Failure(
                    failure.Code!, failure.Category!.Value, failure.Message!, failure.Target);

            // FR-057: one asset, one effective disposal.
            if (await DisposalRules.DisposedElsewhereAsync(context, line.AssetId, excludeOperationId: 0, ct))
                return Result<CreateDisposalResult>.Failure(
                    ErrorCodes.Assets.DisposalMustBeWholeAsset, ErrorCategory.BusinessRule,
                    $"الأصل في السطر {i + 1} مستبعد بالفعل في مستند ساري.",
                    nameof(CreateDisposalCommand.Lines));
        }

        if (!await ReferencesExistAsync(request.Lines, ct))
            return Result<CreateDisposalResult>.Failure(
                ErrorCodes.Request.ValidationFailed, ErrorCategory.Validation,
                "مرجع طرف أو عملة في سطر الاستبعاد غير موجود.", nameof(CreateDisposalCommand.Lines));

        var operationDate = request.OperationDate ?? DateOnly.FromDateTime(DateTime.UtcNow);

        var operation = new AssetOperation
        {
            OperationNumber = await sequence.GenerateNextNumberAsync(
                ReceiptSourceTypes.AssetOperationDocumentType, ct),
            OperationType = AssetOperationType.Disposal,
            OperationDate = operationDate,
            Status = AssetOperationStatus.Draft,
            Reason = string.IsNullOrWhiteSpace(request.Reason) ? null : request.Reason.Trim(),
            Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim(),
            FiscalPeriodId = await context.FiscalPeriods
                .Where(p => p.StartDate <= operationDate && operationDate <= p.EndDate)
                .Select(p => (int?)p.Id)
                .FirstOrDefaultAsync(ct)
        };

        var header = new AssetDisposal
        {
            AssetOperation = operation,
            DecisionReference = request.DecisionReference.Trim()
        };
        context.AssetDisposals.Add(header);

        try
        {
            await context.SaveChangesAsync(ct);

            for (var i = 0; i < request.Lines.Count; i++)
            {
                context.AssetDisposalLines.Add(BuildLine(header.AssetOperationId, i + 1, request.Lines[i]));
            }

            await context.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result<CreateDisposalResult>.Failure(
                ErrorCodes.Request.ConcurrencyConflict, ErrorCategory.Conflict,
                "تعذّر حفظ عملية الاستبعاد بسبب تعديل متزامن.");
        }

        return Result<CreateDisposalResult>.Success(new CreateDisposalResult(
            operation.Id, operation.RowVersion));
    }

    /// <summary>
    /// The draft row: the proceeds arithmetic already in its final shape, the
    /// snapshot still empty. The book value the identity subtracts is zero until
    /// execution, so the check constraint holds for a row in any state.
    /// </summary>
    private static AssetDisposalLine BuildLine(
        int assetOperationId, int lineNumber, DisposalLineInput input)
    {
        var proceedsBase = DisposalRules.ProceedsBase(input.SaleProceeds, input.ExchangeRateToBase);
        var netProceedsBase = proceedsBase - input.DisposalCostBase;

        return new AssetDisposalLine
        {
            AssetOperationId = assetOperationId,
            LineNumber = lineNumber,
            AssetId = input.AssetId,
            DisposalMethod = input.DisposalMethod,
            SaleCurrencyId = input.SaleCurrencyId,
            SaleProceeds = input.SaleProceeds,
            ExchangeRateToBase = input.ExchangeRateToBase,
            SaleProceedsBase = proceedsBase,
            DisposalCostBase = input.DisposalCostBase,
            BookValueAtDisposal = 0m,
            NetProceedsBase = netProceedsBase,
            GainOrLoss = netProceedsBase,
            RecipientPartyId = input.RecipientPartyId,
            ExclusionDocumentReference = string.IsNullOrWhiteSpace(input.ExclusionDocumentReference)
                ? null
                : input.ExclusionDocumentReference.Trim(),
            Notes = string.IsNullOrWhiteSpace(input.Notes) ? null : input.Notes.Trim()
        };
    }

    private async Task<bool> ReferencesExistAsync(
        IReadOnlyList<DisposalLineInput> lines, CancellationToken ct)
    {
        var currencyIds = lines.Where(l => l.SaleCurrencyId is not null)
            .Select(l => l.SaleCurrencyId!.Value).Distinct().ToList();
        var partyIds = lines.Where(l => l.RecipientPartyId is not null)
            .Select(l => l.RecipientPartyId!.Value).Distinct().ToList();

        if (currencyIds.Count > 0
            && await context.Currencies.CountAsync(c => currencyIds.Contains(c.Id), ct) != currencyIds.Count)
            return false;

        if (partyIds.Count > 0
            && await context.Parties.CountAsync(p => partyIds.Contains(p.Id), ct) != partyIds.Count)
            return false;

        return true;
    }
}

public class CreateDisposalCommandValidator : AbstractValidator<CreateDisposalCommand>
{
    public CreateDisposalCommandValidator()
    {
        RuleFor(x => x.DecisionReference)
            .NotEmpty().WithMessage("مرجع قرار الاستبعاد مطلوب.");

        RuleFor(x => x.Lines)
            .NotEmpty().WithMessage("يجب تحديد أصل واحد على الأقل للاستبعاد.");
    }
}
