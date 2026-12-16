using ERP_Government.Domain.Events.Assets;

namespace ERP_Government.Domain.Assets.Services;

/// <summary>
/// One group's signed movement totals inside a revaluation or impairment — the
/// operands the entry legs are built from (FR-066, FR-071, FR-074).
/// </summary>
/// <param name="AssetGroupId">The group the movement belongs to.</param>
/// <param name="GrossDelta"><c>New − Old</c> of the gross amount (zero for an impairment).</param>
/// <param name="AccumulatedDepreciationDelta"><c>New − Old</c> of accumulated depreciation.</param>
/// <param name="AccumulatedImpairmentDelta"><c>New − Old</c> of accumulated impairment.</param>
/// <param name="AssetAccountId">Group wiring; required only when <paramref name="GrossDelta"/> is nonzero.</param>
/// <param name="AccumulatedDepreciationAccountId">Required only when its delta is nonzero.</param>
/// <param name="AccumulatedImpairmentAccountId">Required only when its delta is nonzero.</param>
/// <param name="DisposalAccountId">The balancing account; required when the movement does not self-balance.</param>
public sealed record ValuationGroupMovement(
    int AssetGroupId,
    decimal GrossDelta,
    decimal AccumulatedDepreciationDelta,
    decimal AccumulatedImpairmentDelta,
    int? AssetAccountId,
    int? AccumulatedDepreciationAccountId,
    int? AccumulatedImpairmentAccountId,
    int? DisposalAccountId);

/// <summary>Which group account a movement needs but the group does not have.</summary>
public enum ValuationAccountRole
{
    AssetAccount,
    AccumulatedDepreciationAccount,
    AccumulatedImpairmentAccount,
    DisposalAccount
}

/// <summary>
/// The one place a revaluation or impairment turns into journal lines: per group,
/// the gross and accumulator deltas take their own legs and whatever is left over
/// balances on the group's disposal account, so the entry always balances
/// (double-entry invariant) and an account is demanded only when a nonzero leg
/// actually lands on it (FR-007, FR-067, FR-074).
/// </summary>
/// <remarks>
/// Convention: a credit-balance accumulator's increase is a credit, so its
/// contribution to <c>debits − credits</c> is <c>−delta</c>. The residual —
/// <c>−(grossDelta − accumDepDelta − accumImpDelta)</c> — is the balancing leg.
/// With no reserve or surplus account in the schema (FR-006), that residual is
/// the signed book-value change, and the disposal account is the module's
/// balancing counter-account.
/// </remarks>
public static class AssetValuationPostingLines
{
    /// <summary>
    /// The first account this movement needs but the group does not wire, or
    /// <see langword="null"/> when every nonzero leg has an account.
    /// </summary>
    public static ValuationAccountRole? MissingAccount(ValuationGroupMovement movement)
    {
        if (movement.GrossDelta != 0m && movement.AssetAccountId is null)
            return ValuationAccountRole.AssetAccount;

        if (movement.AccumulatedDepreciationDelta != 0m
            && movement.AccumulatedDepreciationAccountId is null)
            return ValuationAccountRole.AccumulatedDepreciationAccount;

        if (movement.AccumulatedImpairmentDelta != 0m
            && movement.AccumulatedImpairmentAccountId is null)
            return ValuationAccountRole.AccumulatedImpairmentAccount;

        if (Residual(movement) != 0m && movement.DisposalAccountId is null)
            return ValuationAccountRole.DisposalAccount;

        return null;
    }

    /// <summary>
    /// The balanced legs of every movement. An empty result means the movement
    /// is all zeros and has no entry to ask for; a missing account throws — the
    /// caller checks <see cref="MissingAccount"/> first.
    /// </summary>
    /// <exception cref="InvalidOperationException">An account a nonzero leg needs is absent.</exception>
    public static IReadOnlyList<AssetOperationEntryLine> Build(
        IReadOnlyList<ValuationGroupMovement> movements,
        int currencyId,
        string narration)
    {
        var lines = new List<AssetOperationEntryLine>(movements.Count * 4);

        foreach (var movement in movements)
        {
            if (MissingAccount(movement) is { } missing)
                throw new InvalidOperationException(
                    $"Movement {movement.AssetGroupId} needs account {missing}.");

            AddLeg(lines, movement.AssetAccountId, movement.GrossDelta, currencyId, narration);
            AddLeg(lines, movement.AccumulatedDepreciationAccountId,
                -movement.AccumulatedDepreciationDelta, currencyId, narration);
            AddLeg(lines, movement.AccumulatedImpairmentAccountId,
                -movement.AccumulatedImpairmentDelta, currencyId, narration);
            AddLeg(lines, movement.DisposalAccountId, Residual(movement), currencyId, narration);
        }

        return lines;
    }

    /// <summary>
    /// قيد إضافة التكلفة (DEP-043): مدين حساب الأصل، دائن الحساب المقابل،
    /// بالمبلغ الأساسي المجمّد وبسعر صرف ١ لأن الأسطر بعملة الأساس.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">المبلغ غير موجب — لا يوجد قيد.</exception>
    public static IReadOnlyList<AssetOperationEntryLine> BuildCostAddition(
        int assetAccountId,
        int counterAccountId,
        decimal amountBase,
        int currencyId,
        string narration)
    {
        if (amountBase <= 0m)
            throw new ArgumentOutOfRangeException(
                nameof(amountBase), amountBase, "A cost addition must be positive.");

        return
        [
            new AssetOperationEntryLine
            {
                AccountId = assetAccountId,
                CurrencyId = currencyId,
                ExchangeRate = 1,
                Debit = amountBase,
                Description = narration
            },
            new AssetOperationEntryLine
            {
                AccountId = counterAccountId,
                CurrencyId = currencyId,
                ExchangeRate = 1,
                Credit = amountBase,
                Description = narration
            }
        ];
    }

    private static decimal Residual(ValuationGroupMovement movement) =>
        -(movement.GrossDelta
            - movement.AccumulatedDepreciationDelta
            - movement.AccumulatedImpairmentDelta);

    private static void AddLeg(
        List<AssetOperationEntryLine> lines,
        int? accountId,
        decimal contribution,
        int currencyId,
        string narration)
    {
        if (contribution == 0m)
            return;

        lines.Add(new AssetOperationEntryLine
        {
            AccountId = accountId!.Value,
            CurrencyId = currencyId,
            ExchangeRate = 1,
            Debit = contribution > 0m ? contribution : 0m,
            Credit = contribution < 0m ? -contribution : 0m,
            Description = narration
        });
    }
}
