using ERP_Government.Application.Accounting.Common.Interfaces;
using ERP_Government.Application.Assets.Operations.Common;
using ERP_Government.Application.Assets.Registrations.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Assets.Services;
using ERP_Government.Domain.Events.Assets;
using ERP_Government.Domain.FinancialSettings.Enums;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.Assets.Registrations.Commands.ExecuteRegistration;

/// <summary>
/// FR-039c…FR-050, contracts §4: the approved → posting edge of a registration.
/// Every rule the link step applied is re-checked from the stored rows — the count
/// source's completion and review (FR-039d), the per-line claim (FR-039c), the
/// single recognition (FR-040), the cost path and the opening-balance restriction
/// (FR-041, FR-046) — then <c>RecognizedCost</c> is frozen in base currency with
/// the rate and its date (FR-047) and the recognition entry is asked for, unless
/// the document attaches to an entry that already exists, which must not recognise
/// anything twice (FR-050).
/// </summary>
[Authorize(Policy = PermissionCodes.AssetRegistrationsExecute)]
public record ExecuteRegistrationCommand(int AssetOperationId) : IRequest<Result>;

public class ExecuteRegistrationCommandHandler(
    IApplicationDbContext context,
    IUser user,
    IExchangeRateResolver exchangeRates) : IRequestHandler<ExecuteRegistrationCommand, Result>
{
    public async Task<Result> Handle(ExecuteRegistrationCommand request, CancellationToken ct)
    {
        var operation = await context.AssetOperations
            .FirstOrDefaultAsync(o => o.Id == request.AssetOperationId, ct);
        if (operation is null || operation.OperationType != AssetOperationType.Registration)
            return Result.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.NotFound,
                "عملية التسجيل غير موجودة.",
                nameof(ExecuteRegistrationCommand.AssetOperationId));

        if (operation.Status is AssetOperationStatus.Cancelled or AssetOperationStatus.Reversed)
            return Result.Failure(
                ErrorCodes.Assets.OperationCancelled, ErrorCategory.BusinessRule,
                "عملية التسجيل ملغاة أو معكوسة ولا يمكن تنفيذها.",
                nameof(ExecuteRegistrationCommand.AssetOperationId));

        if (operation.Status == AssetOperationStatus.Completed)
            return Result.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.Conflict,
                "نُفّذت عملية التسجيل مسبقًا.",
                nameof(ExecuteRegistrationCommand.AssetOperationId));

        if (operation.Status != AssetOperationStatus.Approved)
            return Result.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.BusinessRule,
                "لا يُنفَّذ ما لم يكن معتمدًا.",
                nameof(ExecuteRegistrationCommand.AssetOperationId));

        // FR-102 (R13): a backdated execution must not silently contradict a live
        // later effect on the same asset — the later correction is handled first.
        if (await OperationPeriodGuard.EnsureNoConflictingLaterOperationAsync(
                context, operation, ct) is { } regConflict)
            return regConflict;

        var header = await context.AssetRegistrations
            .FirstOrDefaultAsync(h => h.AssetOperationId == operation.Id, ct);
        if (header is null)
            return Result.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.BusinessRule,
                "رأس التسجيل غير موجود لهذه العملية.",
                nameof(ExecuteRegistrationCommand.AssetOperationId));

        var lines = await context.AssetRegistrationLines
            .Where(l => l.AssetOperationId == operation.Id)
            .OrderBy(l => l.LineNumber)
            .ToListAsync(ct);
        if (lines.Count == 0)
            return Result.Failure(
                ErrorCodes.Assets.OperationHasNoLines, ErrorCategory.BusinessRule,
                "لا يمكن تنفيذ تسجيل بدون أسطر.",
                nameof(ExecuteRegistrationCommand.AssetOperationId));

        var baseCurrencyId = await context.Currencies
            .Where(c => c.IsBase && c.IsActive)
            .Select(c => (int?)c.Id)
            .FirstOrDefaultAsync(ct);
        if (baseCurrencyId is null)
            return Result.Failure(
                ErrorCodes.FinancialSettings.CurrencyNotFound, ErrorCategory.NotFound,
                "لا توجد عملة أساس مفعّلة لإنشاء القيد.");

        var countLineIds = lines
            .Where(l => l.SourceCountLineId.HasValue)
            .Select(l => l.SourceCountLineId!.Value)
            .Distinct()
            .ToList();

        var countLines = countLineIds.Count == 0
            ? []
            : await context.AssetCountLines
                .Where(l => countLineIds.Contains(l.Id))
                .ToDictionaryAsync(l => l.Id, ct);

        var countOperationIds = countLines.Values
            .Select(l => l.AssetOperationId)
            .Distinct()
            .ToList();

        var counts = countOperationIds.Count == 0
            ? []
            : await context.AssetCounts
                .Where(c => countOperationIds.Contains(c.AssetOperationId))
                .ToDictionaryAsync(c => c.AssetOperationId, ct);

        var countOperations = countOperationIds.Count == 0
            ? []
            : await context.AssetOperations
                .Where(o => countOperationIds.Contains(o.Id))
                .ToDictionaryAsync(o => o.Id, ct);

        foreach (var line in lines)
        {
            var openingFailure = RegistrationRules.OpeningBalances(
                header.SourceType, line.AccumulatedDepreciation, line.AccumulatedImpairment);
            if (!openingFailure.Succeeded)
                return openingFailure;

            var pathFailure = RegistrationRules.CostPath(
                line.PurchaseCost, line.AdditionalCosts, line.MeasurementAmount);
            if (!pathFailure.Succeeded)
                return pathFailure;

            // FR-103: basis amounts are never negative, and the accumulators
            // cannot exceed the gross — re-stated from the stored rows (R23).
            var amountsFailure = RegistrationRules.NonNegativeAmounts(
                line.PurchaseCost,
                line.AdditionalCosts,
                line.MeasurementAmount,
                line.AccumulatedDepreciation,
                line.AccumulatedImpairment,
                line.ResidualValueBaseAmount);
            if (!amountsFailure.Succeeded)
                return amountsFailure;

            var boundsFailure = RegistrationRules.AccumulatorBounds(
                line.PurchaseCost,
                line.AdditionalCosts,
                line.AccumulatedDepreciation,
                line.AccumulatedImpairment);
            if (!boundsFailure.Succeeded)
                return boundsFailure;

            var currencyFailure = RegistrationRules.OpeningCurrency(
                header.SourceType, line.CurrencyId, baseCurrencyId.Value);
            if (!currencyFailure.Succeeded)
                return currencyFailure;

            if (line.SourceCountLineId is int countLineId)
            {
                countLines.TryGetValue(countLineId, out var countLine);
                counts.TryGetValue(countLine?.AssetOperationId ?? 0, out var count);
                countOperations.TryGetValue(countLine?.AssetOperationId ?? 0, out var countOperation);

                // FR-039d, execution time: the same gate the link step applied.
                var countFailure = RegistrationRules.ValidateCountSource(count, countOperation);
                if (!countFailure.Succeeded)
                    return countFailure;

                // FR-039c: the claim must still be this operation's own — the
                // pointer is set atomically at link time, so a line whose claim
                // points elsewhere belongs to another registration (R09).
                if (countLine is { AssetId: null }
                    && countLine.AssetRegistrationOperationId is not null
                    && countLine.AssetRegistrationOperationId != operation.Id)
                {
                    return Result.Failure(
                        ErrorCodes.Assets.CountLineAlreadyRegistered, ErrorCategory.Conflict,
                        "سطر الجرد هذا مرتبط بتسجيل آخر.",
                        nameof(ExecuteRegistrationCommand.AssetOperationId));
                }
            }

            var rateResult = await ResolveRateAsync(line, operation, baseCurrencyId.Value, ct);
            if (rateResult is not null)
                return rateResult;

            var documentAmount = line.MeasurementAmount ?? (line.PurchaseCost ?? 0m) + line.AdditionalCosts;
            if (documentAmount <= 0m)
                return Result.Failure(
                    ErrorCodes.Request.ValidationFailed, ErrorCategory.Validation,
                    $"لا يوجد مبلغ معترف به في السطر {line.LineNumber}.",
                    nameof(ExecuteRegistrationCommand.AssetOperationId));

            line.RecognizedCost = Math.Round(
                documentAmount * line.ExchangeRate!.Value, 2, MidpointRounding.AwayFromZero);
        }

        var assetIds = lines.Select(l => l.AssetId).Distinct().ToList();
        var duplicateAssetId = await context.AssetRegistrationLines
            .Where(l => assetIds.Contains(l.AssetId)
                && l.AssetOperationId != operation.Id
                && context.AssetOperations.Any(o =>
                    o.Id == l.AssetOperationId
                    && (o.Status == AssetOperationStatus.Completed
                        || (o.Status == AssetOperationStatus.Approved
                            && o.ExecutedById != null))))
            .Select(l => (int?)l.AssetId)
            .FirstOrDefaultAsync(ct);

        if (duplicateAssetId is not null)
            return Result.Failure(
                ErrorCodes.Assets.RecognitionAlreadyExists, ErrorCategory.Conflict,
                "يوجد اعتراف فعال آخر بنفس الأصل؛ لا يُسمح باعتراف ثانٍ.",
                nameof(ExecuteRegistrationCommand.AssetOperationId));

        operation.ExecutedById = user.Id;
        operation.ExecutedAt = DateTimeOffset.UtcNow;

        if (header.AccountingMode == AccountingMode.LinkExistingEntry)
        {
            // FR-050: the entry already exists, so no posting request is raised and
            // no second recognition is produced; the document simply completes.
            // FR-093: in this mode the four allocation fields are mandatory — every
            // registration line must already carry at least one allocation row,
            // otherwise the document would complete with no recorded accounting
            // trace at all (R10).
            var allocatedLineIds = await context.AssetOperationJournalEntries
                .Where(l => l.AssetOperationId == operation.Id
                    && l.LinkPurpose == AssetJournalLinkPurpose.Allocation
                    && l.AssetRegistrationLineId != null)
                .Select(l => l.AssetRegistrationLineId!.Value)
                .Distinct()
                .ToListAsync(ct);

            var unallocatedLines = lines
                .Where(l => !allocatedLineIds.Contains(l.Id))
                .Select(l => l.LineNumber)
                .ToList();

            if (unallocatedLines.Count > 0)
            {
                return Result.Failure(
                    ErrorCodes.Assets.AllocationFieldsRequired, ErrorCategory.BusinessRule,
                    $"التخصيص إلزامي عند الربط بقيَد قائمة؛ السطور غير المخصصة: {string.Join("، ", unallocatedLines)}.",
                    nameof(ExecuteRegistrationCommand.AssetOperationId));
            }

            // Completing the recognition is what moves the cards — the same rule the
            // posting-confirmation path applies, applied in this same save so the
            // completion and the activation cannot tear apart.
            var linkedAssetIds = lines.Select(l => l.AssetId).Distinct().ToList();
            var linkedCards = await context.Assets
                .Where(a => linkedAssetIds.Contains(a.Id)
                    && (a.Status == AssetAssetStatus.Draft
                        || a.Status == AssetAssetStatus.Registered))
                .ToListAsync(ct);

            foreach (var card in linkedCards)
            {
                if (card.Status == AssetAssetStatus.Draft)
                {
                    card.TransitionToRegistered();
                }

                card.Activate(
                    lines.First(l => l.AssetId == card.Id).AvailableForUseDate
                    ?? operation.OperationDate);
            }

            operation.Status = AssetOperationStatus.Completed;
            return await SaveAsync();
        }

        var narration = $"اعتراف بأصول — {operation.OperationNumber}";
        var entryLines = await BuildEntryLinesAsync(
            lines, header, baseCurrencyId.Value, narration, ct);

        if (entryLines is null)
            return Result.Failure(
                ErrorCodes.Accounting.AccountNotFound, ErrorCategory.NotFound,
                "حساب مجموعة الأصول غير مكتمل لترحيل الاعتراف.",
                nameof(ExecuteRegistrationCommand.AssetOperationId));

        if (entryLines.Count == 0)
            return Result.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.BusinessRule,
                "لا يوجد مبلغ معترف به للترحيل.",
                nameof(ExecuteRegistrationCommand.AssetOperationId));

        operation.RequestPostingAttempt(entryLines, narration);

        return await SaveAsync();
    }

    private async Task<Result> SaveAsync()
    {
        try
        {
            await context.SaveChangesAsync(CancellationToken.None);
            return Result.Success();
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure(
                ErrorCodes.Request.ConcurrencyConflict, ErrorCategory.Conflict,
                "تعذّر تنفيذ عملية التسجيل بسبب تعديل متزامن.");
        }
    }

    /// <summary>Resolves and freezes the line's rate and rate date (FR-047); null means settled.</summary>
    private async Task<Result?> ResolveRateAsync(
        AssetRegistrationLine line,
        AssetOperation operation,
        int baseCurrencyId,
        CancellationToken ct)
    {
        if (line.CurrencyId == baseCurrencyId)
        {
            line.ExchangeRate = 1m;
            line.ExchangeRateDate = null;
            return null;
        }

        if (line.ExchangeRate is decimal storedRate)
        {
            if (storedRate <= 0m)
                return Result.Failure(
                    ErrorCodes.Assets.ExchangeRateRequired, ErrorCategory.Validation,
                    $"سعر الصرف غير صالح في السطر {line.LineNumber}.",
                    nameof(ExecuteRegistrationCommand.AssetOperationId));

            line.ExchangeRate = storedRate;
            line.ExchangeRateDate = line.ExchangeRateDate
                ?? line.AvailableForUseDate
                ?? line.AcquisitionDate
                ?? operation.OperationDate;
            return null;
        }

        var effectiveDate = line.AvailableForUseDate ?? line.AcquisitionDate ?? operation.OperationDate;
        var effective = await exchangeRates.GetEffectiveRateAsync(
            baseCurrencyId, line.CurrencyId, effectiveDate, ExchangeRateType.Official, ct);

        if (effective is null)
            return Result.Failure(
                ErrorCodes.Assets.ExchangeRateMissing, ErrorCategory.NotFound,
                $"لا يوجد سعر صرف للعملة في السطر {line.LineNumber} بتاريخ {effectiveDate:yyyy-MM-dd}.",
                nameof(ExecuteRegistrationCommand.AssetOperationId));

        line.ExchangeRate = effective.Rate;
        line.ExchangeRateDate = effective.ResolvedRateDate;
        return null;
    }

    /// <summary>
    /// The recognition legs: each asset group's gross amount on its asset account,
    /// each opening accumulator on its own accumulated account, and the book value
    /// that remains balanced on the document's counter account — so the entry always
    /// balances (FR-045) and an account is demanded only for a nonzero leg.
    /// </summary>
    private async Task<IReadOnlyList<AssetOperationEntryLine>?> BuildEntryLinesAsync(
        IReadOnlyList<AssetRegistrationLine> lines,
        AssetRegistration header,
        int baseCurrencyId,
        string narration,
        CancellationToken ct)
    {
        var counterAccountId = header.CounterAccountId;
        if (counterAccountId is null)
            return null;

        var assetIds = lines.Select(l => l.AssetId).Distinct().ToList();
        var assets = await context.Assets
            .Where(a => assetIds.Contains(a.Id))
            .AsNoTracking()
            .ToListAsync(ct);
        var assetsById = assets.ToDictionary(a => a.Id);

        var linesByGroup = new Dictionary<int, List<AssetRegistrationLine>>();
        foreach (var line in lines)
        {
            if (!assetsById.TryGetValue(line.AssetId, out var asset))
                return null;

            if (!linesByGroup.TryGetValue(asset.AssetGroupId, out var groupLines))
            {
                groupLines = [];
                linesByGroup.Add(asset.AssetGroupId, groupLines);
            }

            groupLines.Add(line);
        }

        var groups = await context.AssetGroups
            .Where(g => linesByGroup.Keys.Contains(g.Id))
            .AsNoTracking()
            .ToListAsync(ct);
        var groupsById = groups.ToDictionary(g => g.Id);

        var movements = new List<ValuationGroupMovement>(linesByGroup.Count);

        foreach (var (groupId, groupLines) in linesByGroup)
        {
            if (!groupsById.TryGetValue(groupId, out var group))
                return null;

            movements.Add(new ValuationGroupMovement(
                AssetGroupId: groupId,
                GrossDelta: groupLines.Sum(l => l.RecognizedCost ?? 0m),
                AccumulatedDepreciationDelta: groupLines.Sum(l => l.AccumulatedDepreciation),
                AccumulatedImpairmentDelta: groupLines.Sum(l => l.AccumulatedImpairment),
                AssetAccountId: group.AssetAccountId,
                AccumulatedDepreciationAccountId: group.AccumulatedDepreciationAccountId,
                AccumulatedImpairmentAccountId: group.AccumulatedImpairmentAccountId,
                DisposalAccountId: counterAccountId));
        }

        foreach (var movement in movements)
        {
            if (AssetValuationPostingLines.MissingAccount(movement) is { })
                return null;
        }

        return AssetValuationPostingLines.Build(movements, baseCurrencyId, narration);
    }
}

public class ExecuteRegistrationCommandValidator : AbstractValidator<ExecuteRegistrationCommand>
{
    public ExecuteRegistrationCommandValidator()
    {
        RuleFor(x => x.AssetOperationId)
            .GreaterThan(0).WithMessage("يجب تحديد عملية التسجيل.");
    }
}
