using ERP_Government.Domain.Assets.Enums;

namespace ERP_Government.Application.Common.Services;

/// <summary>
/// The single place the carrying-value projection is computed (FR-005, FR-045,
/// research D8/D21). Never persisted.
/// </summary>
/// <remarks>
/// <c>data-model.md</c> §18 as a signed sum over eligible effects: an original
/// whose current status is <c>Completed</c> or <c>Reversed</c>, plus a completed
/// reversal subtracting its original's frozen effect exactly once, each filtered
/// by its own <c>OperationDate</c>. The operands arrive from
/// <see cref="LoadEffectsAsync"/>; the arithmetic lives only in
/// <see cref="ComputeValuation"/> — no table stores the total (FR-005, D14).
/// </remarks>
public class AssetValuationService(IApplicationDbContext context) : IAssetValuationService
{
    public async Task<AssetValuation> GetValueAsync(int assetId, DateOnly? asOfDate = null, CancellationToken ct = default)
    {
        var values = await GetValuesAsync([assetId], asOfDate, ct);
        return values.TryGetValue(assetId, out var value) ? value : ComputeValuation([], asOfDate);
    }

    public async Task<decimal> GetRecoveryCeilingAsync(int assetId, DateOnly? asOfDate = null, CancellationToken ct = default)
    {
        var value = await GetValueAsync(assetId, asOfDate, ct);
        return value.GrossRegistrationAmount + value.NetCostAddition + value.NetRevaluation
            - value.AccumulatedDepreciation;
    }

    public async Task<IReadOnlyDictionary<int, AssetValuation>> GetValuesAsync(
        IReadOnlyList<int> assetIds, DateOnly? asOfDate = null, CancellationToken ct = default)
    {
        if (assetIds.Count == 0)
            return new Dictionary<int, AssetValuation>();

        var known = await context.Assets
            .Where(a => assetIds.Contains(a.Id))
            .Select(a => a.Id)
            .ToListAsync(ct);

        var effects = await LoadEffectsAsync(known, ct);
        var effectsByAsset = effects
            .GroupBy(e => e.AssetId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<AssetOperationEffect>)g.ToList());

        return known.ToDictionary(
            id => id,
            id => ComputeValuation(effectsByAsset.TryGetValue(id, out var rows) ? rows : [], asOfDate));
    }

    /// <summary>
    /// Loads the §18 operands for the given assets — one block per specialised
    /// line table (registration, depreciation, impairment, revaluation,
    /// disposal), plus each type's reversal rows from <c>AssetOperations</c>.
    /// </summary>
    /// <remarks>
    /// Each line table belongs to its own user story (registration US2, disposal
    /// US5, depreciation US6, revaluation/impairment US7) and only the stories
    /// that own a block add it; the projection and its status rules never change.
    /// Revaluation and impairment (US7) also synthesise a reversal row per
    /// original line when the reversal operation carries no lines of its own —
    /// an operation-level reversal has line rows only for the originals it was
    /// raised against, so its per-asset effect is built from those originals'
    /// frozen operands (FR-045a). A block that does not exist yet loads nothing,
    /// and an absent block is indistinguishable from an empty one: the explicit
    /// zero keeps research D14's guarantee that no figure is ever fabricated.
    /// </remarks>
    protected virtual async Task<IReadOnlyList<AssetOperationEffect>> LoadEffectsAsync(
        IReadOnlyList<int> assetIds, CancellationToken ct)
    {
        var effects = new List<AssetOperationEffect>();

        // US2 block: registration lines — the execution-frozen recognition gross and
        // the opening accumulators are the projection's starting terms (FR-044, FR-046).
        var registrationRows = await (
            from line in context.AssetRegistrationLines
            join operation in context.AssetOperations on line.AssetOperationId equals operation.Id
            join header in context.AssetRegistrations on line.AssetOperationId equals header.AssetOperationId
            where assetIds.Contains(line.AssetId)
            select new
            {
                line.AssetId,
                line.RecognizedCost,
                line.AccumulatedDepreciation,
                line.AccumulatedImpairment,
                header.SourceType,
                line.BaseCurrencyId,
                OperationId = operation.Id,
                operation.Status,
                operation.OperationDate,
                operation.ReversalOfOperationId
            })
            .ToListAsync(ct);

        foreach (var row in registrationRows)
        {
            // No financial fact exists until execution freezes the gross amount
            // in base currency; a null keeps the line out of the sum (FR-014a).
            if (row.RecognizedCost is not { } recognizedCost)
                continue;

            effects.Add(new AssetOperationEffect
            {
                AssetId = row.AssetId,
                OperationId = row.OperationId,
                OperationType = AssetOperationType.Registration,
                Status = row.Status,
                OperationDate = row.OperationDate,
                ReversalOfOperationId = row.ReversalOfOperationId,
                RecognizedCost = recognizedCost,
                OpeningAccumulatedDepreciation = row.AccumulatedDepreciation,
                OpeningAccumulatedImpairment = row.AccumulatedImpairment,
                RegistrationSource = row.SourceType,
                BaseCurrencyId = row.BaseCurrencyId
            });
        }

        AddReversalShells(effects, await LoadReversalOperationsAsync(
            AssetOperationType.Registration, ct), AssetOperationType.Registration,
            registrationRows.Select(r => (r.OperationId, r.AssetId)).ToList());

        // US6 block: depreciation lines — the approved charge of each completed run.
        var depreciationRows = await (
            from line in context.AssetDepreciationLines
            join operation in context.AssetOperations on line.AssetOperationId equals operation.Id
            where assetIds.Contains(line.AssetId)
            select new
            {
                line.AssetId,
                line.Amount,
                OperationId = operation.Id,
                operation.Status,
                operation.OperationDate,
                operation.ReversalOfOperationId
            })
            .ToListAsync(ct);

        foreach (var row in depreciationRows)
        {
            effects.Add(new AssetOperationEffect
            {
                AssetId = row.AssetId,
                OperationId = row.OperationId,
                OperationType = AssetOperationType.Depreciation,
                Status = row.Status,
                OperationDate = row.OperationDate,
                ReversalOfOperationId = row.ReversalOfOperationId,
                DepreciationAmount = row.Amount
            });
        }

        AddReversalShells(effects, await LoadReversalOperationsAsync(
            AssetOperationType.Depreciation, ct), AssetOperationType.Depreciation,
            depreciationRows.Select(r => (r.OperationId, r.AssetId)).ToList());

        // US7 block: revaluation lines.
        var revaluationRows = await (
            from line in context.AssetRevaluationLines
            join operation in context.AssetOperations on line.AssetOperationId equals operation.Id
            where assetIds.Contains(line.AssetId)
            select new
            {
                line.AssetId,
                line.RevaluationAmount,
                OperationId = operation.Id,
                operation.Status,
                operation.OperationDate,
                operation.ReversalOfOperationId
            })
            .ToListAsync(ct);

        foreach (var row in revaluationRows)
        {
            effects.Add(new AssetOperationEffect
            {
                AssetId = row.AssetId,
                OperationId = row.OperationId,
                OperationType = AssetOperationType.Revaluation,
                Status = row.Status,
                OperationDate = row.OperationDate,
                ReversalOfOperationId = row.ReversalOfOperationId,
                RevaluationAmount = row.RevaluationAmount
            });
        }

        AddReversalShells(effects, await LoadReversalOperationsAsync(
            AssetOperationType.Revaluation, ct), AssetOperationType.Revaluation,
            revaluationRows.Select(r => (r.OperationId, r.AssetId)).ToList());

        // US7 block: impairment lines (the direction comes from the header).
        var impairmentRows = await (
            from line in context.AssetImpairmentLines
            join operation in context.AssetOperations on line.AssetOperationId equals operation.Id
            join header in context.AssetImpairments on line.AssetOperationId equals header.AssetOperationId
            where assetIds.Contains(line.AssetId)
            select new
            {
                line.AssetId,
                line.Amount,
                header.ImpairmentAction,
                OperationId = operation.Id,
                operation.Status,
                operation.OperationDate,
                operation.ReversalOfOperationId
            })
            .ToListAsync(ct);

        foreach (var row in impairmentRows)
        {
            effects.Add(new AssetOperationEffect
            {
                AssetId = row.AssetId,
                OperationId = row.OperationId,
                OperationType = AssetOperationType.Impairment,
                Status = row.Status,
                OperationDate = row.OperationDate,
                ReversalOfOperationId = row.ReversalOfOperationId,
                ImpairmentAmount = row.Amount,
                ImpairmentAction = row.ImpairmentAction
            });
        }

        AddReversalShells(effects, await LoadReversalOperationsAsync(
            AssetOperationType.Impairment, ct), AssetOperationType.Impairment,
            impairmentRows.Select(r => (r.OperationId, r.AssetId)).ToList());

        // US5 block: disposal lines — only the frozen book value leaves the
        // carrying value; the gross amount and both accumulators it stands for
        // are removed with it, while proceeds and costs are never projection
        // terms (FR-061, FR-045).
        var disposalRows = await (
            from line in context.AssetDisposalLines
            join operation in context.AssetOperations on line.AssetOperationId equals operation.Id
            where assetIds.Contains(line.AssetId)
            select new
            {
                line.AssetId,
                line.BookValueAtDisposal,
                OperationId = operation.Id,
                operation.Status,
                operation.OperationDate,
                operation.ReversalOfOperationId
            })
            .ToListAsync(ct);

        foreach (var row in disposalRows)
        {
            effects.Add(new AssetOperationEffect
            {
                AssetId = row.AssetId,
                OperationId = row.OperationId,
                OperationType = AssetOperationType.Disposal,
                Status = row.Status,
                OperationDate = row.OperationDate,
                ReversalOfOperationId = row.ReversalOfOperationId,
                BookValueAtDisposal = row.BookValueAtDisposal
            });
        }

        AddReversalShells(effects, await LoadReversalOperationsAsync(
            AssetOperationType.Disposal, ct), AssetOperationType.Disposal,
            disposalRows.Select(r => (r.OperationId, r.AssetId)).ToList());

        // DEP-043 block: cost additions — the header is the whole document, so one
        // frozen base amount per document raises the asset's total cost.
        var costAdditionRows = await (
            from header in context.AssetCostAdditions
            join operation in context.AssetOperations on header.AssetOperationId equals operation.Id
            where assetIds.Contains(header.AssetId)
            select new
            {
                header.AssetId,
                header.AmountBase,
                OperationId = operation.Id,
                operation.Status,
                operation.OperationDate,
                operation.ReversalOfOperationId
            })
            .ToListAsync(ct);

        foreach (var row in costAdditionRows)
        {
            // No fact exists until execution freezes the base amount (FR-014a).
            if (row.AmountBase is not { } amountBase)
                continue;

            effects.Add(new AssetOperationEffect
            {
                AssetId = row.AssetId,
                OperationId = row.OperationId,
                OperationType = AssetOperationType.CostAddition,
                Status = row.Status,
                OperationDate = row.OperationDate,
                ReversalOfOperationId = row.ReversalOfOperationId,
                CostAdditionAmount = amountBase
            });
        }

        AddReversalShells(effects, await LoadReversalOperationsAsync(
            AssetOperationType.CostAddition, ct), AssetOperationType.CostAddition,
            costAdditionRows.Select(r => (r.OperationId, r.AssetId)).ToList());

        return effects;
    }

    /// <summary>The identity of an operation-level reversal (data-model §17.1).</summary>
    private sealed record ReversalOperationRow(
        int Id, AssetOperationStatus Status, DateOnly OperationDate, int? ReversalOfOperationId);

    private async Task<List<ReversalOperationRow>> LoadReversalOperationsAsync(
        AssetOperationType type, CancellationToken ct) =>
        await (
            from operation in context.AssetOperations
            where operation.OperationType == type && operation.ReversalOfOperationId != null
            select new ReversalOperationRow(
                operation.Id, operation.Status, operation.OperationDate,
                operation.ReversalOfOperationId))
            .ToListAsync(ct);

    /// <summary>
    /// Adds one operand-free reversal shell per original line a line-less
    /// reversal was raised against (FR-045a). The shell carries only identity —
    /// an <see cref="AssetOperationEffect"/> reversal row never carries operands
    /// of its own; the projection subtracts the original's frozen values.
    /// </summary>
    private static void AddReversalShells(
        List<AssetOperationEffect> effects,
        List<ReversalOperationRow> reversals,
        AssetOperationType type,
        List<(int OperationId, int AssetId)> rows)
    {
        foreach (var reversal in reversals)
        {
            if (reversal.ReversalOfOperationId is not { } originalId
                || !rows.Any(r => r.OperationId == originalId))
                continue;

            foreach (var original in rows.Where(r => r.OperationId == originalId))
            {
                if (rows.Any(r => r.OperationId == reversal.Id && r.AssetId == original.AssetId))
                    continue;

                effects.Add(new AssetOperationEffect
                {
                    AssetId = original.AssetId,
                    OperationId = reversal.Id,
                    OperationType = type,
                    Status = reversal.Status,
                    OperationDate = reversal.OperationDate,
                    ReversalOfOperationId = originalId
                });
            }
        }
    }

    /// <summary>data-model.md §18: the one place the arithmetic lives.</summary>
    private static AssetValuation ComputeValuation(
        IReadOnlyList<AssetOperationEffect> effects, DateOnly? asOfDate)
    {
        var eligible = EligibleEffects(effects, asOfDate);

        decimal gross = 0m;
        decimal netCostAddition = 0m;
        decimal netDepreciation = 0m;
        decimal accumulatedDepreciation = 0m;
        decimal accumulatedImpairment = 0m;
        decimal netRevaluation = 0m;
        decimal removedByDisposal = 0m;
        AssetRegistrationSource? registrationSource = null;
        int? baseCurrencyId = null;
        DateOnly? initialRecognitionDate = null;
        DateOnly? lastDepreciationDate = null;

        foreach (var effect in eligible)
        {
            switch (effect.OperationType)
            {
                case AssetOperationType.Registration:
                    // Gross stays gross; the two opening accumulators are deducted once.
                    gross += effect.RecognizedCost;
                    accumulatedDepreciation += effect.OpeningAccumulatedDepreciation;
                    accumulatedImpairment += effect.OpeningAccumulatedImpairment;
                    registrationSource ??= effect.RegistrationSource;
                    baseCurrencyId ??= effect.BaseCurrencyId;
                    if (initialRecognitionDate is null || effect.OperationDate < initialRecognitionDate)
                        initialRecognitionDate = effect.OperationDate;
                    break;

                case AssetOperationType.Depreciation:
                    accumulatedDepreciation += effect.DepreciationAmount;
                    netDepreciation += effect.DepreciationAmount;
                    if (effect.DepreciationAmount > 0m
                        && (lastDepreciationDate is null || effect.OperationDate > lastDepreciationDate))
                        lastDepreciationDate = effect.OperationDate;
                    break;

                case AssetOperationType.Impairment:
                    // −Amount for Recognise, +Amount for Recover.
                    accumulatedImpairment += effect.ImpairmentAction == AssetImpairmentAction.Recognise
                        ? effect.ImpairmentAmount
                        : -effect.ImpairmentAmount;
                    break;

                case AssetOperationType.Revaluation:
                    netRevaluation += effect.RevaluationAmount;
                    break;

                case AssetOperationType.CostAddition:
                    // DEP-043: additions raise the total cost, and with it the
                    // carrying value and the depreciation base.
                    netCostAddition += effect.CostAdditionAmount;
                    break;

                case AssetOperationType.Disposal:
                    // Only the frozen book value leaves the carrying value; proceeds,
                    // disposal costs, and GainOrLoss are never projection terms (FR-045).
                    removedByDisposal += effect.BookValueAtDisposal;
                    break;

                // Receipt, transfer, and count move no money (FR-055, FR-090).
            }
        }

        if (netDepreciation <= 0m)
            lastDepreciationDate = null;

        var hasRecognizedSource = gross > 0m;

        return new AssetValuation(
            HasRecognizedSource: hasRecognizedSource,
            RegistrationSource: hasRecognizedSource ? registrationSource : null,
            InitialRecognitionDate: hasRecognizedSource ? initialRecognitionDate : null,
            BaseCurrencyId: hasRecognizedSource ? baseCurrencyId : null,
            GrossRegistrationAmount: gross,
            NetCostAddition: netCostAddition,
            NetRevaluation: netRevaluation,
            AccumulatedDepreciation: accumulatedDepreciation,
            AccumulatedImpairment: accumulatedImpairment,
            CurrentValue: gross + netCostAddition - accumulatedDepreciation - accumulatedImpairment
                + netRevaluation - removedByDisposal,
            LastDepreciationDate: lastDepreciationDate,
            // The residual-aware authority for depreciation stays
            // DepreciationCalculator.IsFullyDepreciated(asset, valuation).
            IsFullyDepreciated: hasRecognizedSource
                && accumulatedDepreciation >= gross + netCostAddition,
            // FR-014b derives the processing indicator from the outbox, keyed by
            // operation; attributing an operation to an asset needs the line
            // tables, so no pending posting is observable yet.
            HasPendingPosting: false);
    }

    /// <summary>
    /// §18 status and date rules (FR-045, FR-045a, research D21): Draft,
    /// Submitted, Approved, and Cancelled contribute nothing; an original that
    /// has become <c>Reversed</c> stays in the sum; a completed reversal
    /// subtracts its original's frozen effect once, dated by the reversal.
    /// </summary>
    private static List<AssetOperationEffect> EligibleEffects(
        IEnumerable<AssetOperationEffect> effects, DateOnly? asOfDate)
    {
        var dated = new List<AssetOperationEffect>();
        foreach (var effect in effects)
        {
            if (asOfDate is not { } cutoff || effect.OperationDate <= cutoff)
                dated.Add(effect);
        }

        // Keyed per (operation, asset): one operation may carry several assets'
        // lines, and a reversal names the operation, not the line, so without
        // the asset in the key every asset but the last would subtract the wrong
        // original (FR-045a).
        var originals = new Dictionary<(int OperationId, int AssetId), AssetOperationEffect>();
        foreach (var effect in dated)
        {
            if (effect.ReversalOfOperationId is null)
                originals[(effect.OperationId, effect.AssetId)] = effect;
        }

        var eligible = new List<AssetOperationEffect>(dated.Count);
        foreach (var effect in dated)
        {
            if (effect.ReversalOfOperationId is null)
            {
                if (effect.Status is AssetOperationStatus.Completed or AssetOperationStatus.Reversed)
                    eligible.Add(effect);
            }
            else if (effect.Status == AssetOperationStatus.Completed
                && originals.TryGetValue(
                    (effect.ReversalOfOperationId.Value, effect.AssetId), out var original)
                && original.Status is AssetOperationStatus.Completed or AssetOperationStatus.Reversed)
            {
                eligible.Add(Reverse(original, effect));
            }
        }

        return eligible;
    }

    /// <summary>
    /// The reversal's contribution: its original's frozen effect with every
    /// amount negated, the impairment direction flipped, and the reversal's own
    /// identity and effective date (FR-045a).
    /// </summary>
    private static AssetOperationEffect Reverse(AssetOperationEffect original, AssetOperationEffect reversal) => new()
    {
        AssetId = original.AssetId,
        OperationId = reversal.OperationId,
        OperationType = original.OperationType,
        Status = reversal.Status,
        OperationDate = reversal.OperationDate,
        ReversalOfOperationId = reversal.ReversalOfOperationId,
        RecognizedCost = -original.RecognizedCost,
        CostAdditionAmount = -original.CostAdditionAmount,
        OpeningAccumulatedDepreciation = -original.OpeningAccumulatedDepreciation,
        OpeningAccumulatedImpairment = -original.OpeningAccumulatedImpairment,
        RegistrationSource = original.RegistrationSource,
        BaseCurrencyId = original.BaseCurrencyId,
        DepreciationAmount = -original.DepreciationAmount,
        ImpairmentAmount = original.ImpairmentAmount,
        ImpairmentAction = original.ImpairmentAction == AssetImpairmentAction.Recognise
            ? AssetImpairmentAction.Recover
            : AssetImpairmentAction.Recognise,
        RevaluationAmount = -original.RevaluationAmount,
        BookValueAtDisposal = -original.BookValueAtDisposal
    };
}
