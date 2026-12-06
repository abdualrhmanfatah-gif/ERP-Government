using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Assets.Services;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets.Depreciation;

/// <summary>
/// FR-078: the three depreciation methods and their method-specific input matrix —
/// only the inputs of the selected method are used, everything is capped by the
/// depreciable balance, and the result carries the snapshot the line persists.
/// </summary>
[TestFixture]
public class DepreciationMethodTests
{
    private static readonly DateOnly WindowStart = new(2026, 1, 1);
    private static readonly DateOnly MidYear = new(2026, 6, 30);
    private static readonly DateOnly YearEnd = new(2026, 12, 31);

    // ── Straight line ────────────────────────────────────────────────────────

    [Test]
    public void Straight_line_charges_the_window_share_of_the_depreciable_balance()
    {
        var result = DepreciationCalculator.Calculate(SlRequest(
            carryingAmountBefore: 1000m, residualValue: 100m,
            remainingLifeMonths: 60m, from: WindowStart, to: MidYear));

        // (1000 − 100) × 6/60
        result.Amount.ShouldBe(90m);
        result.DepreciableBalance.ShouldBe(900m);
        result.ExceedsBalance.ShouldBeFalse();
        result.Method.ShouldBe(AssetDepreciationMethod.StraightLine);
    }

    [Test]
    public void Straight_line_over_the_whole_remaining_life_charges_the_entire_balance()
    {
        // 2026-01-01 … 2030-12-31 is exactly 60 months, the remaining life.
        var result = DepreciationCalculator.Calculate(SlRequest(
            carryingAmountBefore: 1000m, residualValue: 100m,
            remainingLifeMonths: 60m,
            from: new DateOnly(2026, 1, 1), to: new DateOnly(2030, 12, 31)));

        result.Amount.ShouldBe(900m);
        result.ExceedsBalance.ShouldBeFalse();
    }

    [Test]
    public void Straight_line_whose_window_exceeds_the_remaining_life_is_flagged_as_exceeding_the_balance()
    {
        // FR-081: a window longer than the remaining life would ask for more than
        // the depreciable balance, so the result is flagged for rejection instead
        // of being silently clamped.
        var result = DepreciationCalculator.Calculate(SlRequest(
            carryingAmountBefore: 1000m, residualValue: 100m,
            remainingLifeMonths: 3m, from: WindowStart, to: MidYear));

        result.Amount.ShouldBe(1800m);
        result.DepreciableBalance.ShouldBe(900m);
        result.ExceedsBalance.ShouldBeTrue();
    }

    // ── Declining balance ────────────────────────────────────────────────────

    [Test]
    public void Declining_balance_charges_the_rate_on_the_carrying_value_for_a_full_year()
    {
        var result = DepreciationCalculator.Calculate(DbRequest(
            carryingAmountBefore: 1000m, residualValue: 100m,
            rate: 0.20m, from: WindowStart, to: YearEnd));

        // 1000 × 0.20 × 12/12
        result.Amount.ShouldBe(200m);
        result.ExceedsBalance.ShouldBeFalse();
    }

    [Test]
    public void Declining_balance_for_a_partial_year_is_prorated_by_months()
    {
        var result = DepreciationCalculator.Calculate(DbRequest(
            carryingAmountBefore: 1000m, residualValue: 100m,
            rate: 0.20m, from: WindowStart, to: MidYear));

        // 1000 × 0.20 × 6/12
        result.Amount.ShouldBe(100m);
    }

    [Test]
    public void Declining_balance_whose_amount_passes_the_depreciable_balance_is_flagged()
    {
        var result = DepreciationCalculator.Calculate(DbRequest(
            carryingAmountBefore: 1000m, residualValue: 100m,
            rate: 1.50m, from: WindowStart, to: YearEnd));

        result.Amount.ShouldBe(1500m);
        result.DepreciableBalance.ShouldBe(900m);
        result.ExceedsBalance.ShouldBeTrue();
    }

    [Test]
    public void Declining_balance_exactly_at_the_depreciable_balance_is_not_flagged()
    {
        // 1000 × 0.90 × 12/12 = 900 = 1000 − 100: equality must pass (FR-081).
        var result = DepreciationCalculator.Calculate(DbRequest(
            carryingAmountBefore: 1000m, residualValue: 100m,
            rate: 0.90m, from: WindowStart, to: YearEnd));

        result.Amount.ShouldBe(900m);
        result.ExceedsBalance.ShouldBeFalse();
    }

    // ── Units of production ──────────────────────────────────────────────────

    [Test]
    public void Units_of_production_charges_the_share_of_units_used()
    {
        var result = DepreciationCalculator.Calculate(UopRequest(
            carryingAmountBefore: 1000m, residualValue: 100m,
            unitsUsed: 1500m, remainingUnitsBefore: 10000m));

        // (1000 − 100) × 1500/10000
        result.Amount.ShouldBe(135m);
        result.ExceedsBalance.ShouldBeFalse();
    }

    [Test]
    public void Units_of_production_using_more_units_than_remain_is_flagged_as_exceeding_the_balance()
    {
        var result = DepreciationCalculator.Calculate(UopRequest(
            carryingAmountBefore: 1000m, residualValue: 100m,
            unitsUsed: 20000m, remainingUnitsBefore: 10000m));

        result.Amount.ShouldBe(1800m);
        result.ExceedsBalance.ShouldBeTrue();
    }

    [Test]
    public void Units_of_production_with_no_units_this_window_charges_nothing()
    {
        var result = DepreciationCalculator.Calculate(UopRequest(
            carryingAmountBefore: 1000m, residualValue: 100m,
            unitsUsed: 0m, remainingUnitsBefore: 10000m));

        result.Amount.ShouldBe(0m);
        result.ExceedsBalance.ShouldBeFalse();
    }

    // ── The method-specific input matrix (FR-078) ────────────────────────────

    [Test]
    public void Straight_line_requires_the_remaining_life_and_ignores_other_inputs()
    {
        DepreciationCalculator.HasRequiredInputs(
            AssetDepreciationMethod.StraightLine,
            new DepreciationMethodInputs(RemainingLifeMonths: 60m)).ShouldBeTrue();

        DepreciationCalculator.HasRequiredInputs(
            AssetDepreciationMethod.StraightLine,
            new DepreciationMethodInputs(DepreciationRate: 0.20m)).ShouldBeFalse();

        DepreciationCalculator.HasRequiredInputs(
            AssetDepreciationMethod.StraightLine,
            new DepreciationMethodInputs(RemainingLifeMonths: 0m)).ShouldBeFalse();

        DepreciationCalculator.HasRequiredInputs(
            AssetDepreciationMethod.StraightLine,
            new DepreciationMethodInputs(RemainingLifeMonths: -60m)).ShouldBeFalse();
    }

    [Test]
    public void Declining_balance_requires_the_rate_and_ignores_other_inputs()
    {
        DepreciationCalculator.HasRequiredInputs(
            AssetDepreciationMethod.DecliningBalance,
            new DepreciationMethodInputs(DepreciationRate: 0.20m)).ShouldBeTrue();

        DepreciationCalculator.HasRequiredInputs(
            AssetDepreciationMethod.DecliningBalance,
            new DepreciationMethodInputs(RemainingLifeMonths: 60m)).ShouldBeFalse();

        DepreciationCalculator.HasRequiredInputs(
            AssetDepreciationMethod.DecliningBalance,
            new DepreciationMethodInputs()).ShouldBeFalse();

        DepreciationCalculator.HasRequiredInputs(
            AssetDepreciationMethod.DecliningBalance,
            new DepreciationMethodInputs(DepreciationRate: -0.10m)).ShouldBeFalse();
    }

    [Test]
    public void Units_of_production_requires_both_the_used_and_the_remaining_units()
    {
        DepreciationCalculator.HasRequiredInputs(
            AssetDepreciationMethod.UnitsOfProduction,
            new DepreciationMethodInputs(UnitsUsed: 100m, RemainingUnitsBefore: 1000m)).ShouldBeTrue();

        DepreciationCalculator.HasRequiredInputs(
            AssetDepreciationMethod.UnitsOfProduction,
            new DepreciationMethodInputs(UnitsUsed: 100m)).ShouldBeFalse();

        DepreciationCalculator.HasRequiredInputs(
            AssetDepreciationMethod.UnitsOfProduction,
            new DepreciationMethodInputs(RemainingUnitsBefore: 1000m)).ShouldBeFalse();

        DepreciationCalculator.HasRequiredInputs(
            AssetDepreciationMethod.UnitsOfProduction,
            new DepreciationMethodInputs(UnitsUsed: -100m, RemainingUnitsBefore: 1000m)).ShouldBeFalse();

        DepreciationCalculator.HasRequiredInputs(
            AssetDepreciationMethod.UnitsOfProduction,
            new DepreciationMethodInputs(UnitsUsed: 100m, RemainingUnitsBefore: 0m)).ShouldBeFalse();
    }

    [Test]
    public void Straight_line_uses_only_the_life_never_the_rate()
    {
        var withRate = DepreciationCalculator.Calculate(SlRequest(
            carryingAmountBefore: 1000m, residualValue: 100m,
            remainingLifeMonths: 60m, from: WindowStart, to: MidYear,
            inputs: new DepreciationMethodInputs(RemainingLifeMonths: 60m, DepreciationRate: 9.99m)));

        var withoutRate = DepreciationCalculator.Calculate(SlRequest(
            carryingAmountBefore: 1000m, residualValue: 100m,
            remainingLifeMonths: 60m, from: WindowStart, to: MidYear));

        withRate.Amount.ShouldBe(withoutRate.Amount);
        withRate.Amount.ShouldBe(90m);
    }

    [Test]
    public void Declining_balance_uses_only_the_rate_never_the_remaining_life()
    {
        var withLife = DepreciationCalculator.Calculate(DbRequest(
            carryingAmountBefore: 1000m, residualValue: 100m,
            rate: 0.20m, from: WindowStart, to: MidYear,
            inputs: new DepreciationMethodInputs(RemainingLifeMonths: 1m, DepreciationRate: 0.20m)));

        withLife.Amount.ShouldBe(100m);
    }

    [Test]
    public void Units_of_production_uses_only_the_units_never_life_or_rate()
    {
        var result = DepreciationCalculator.Calculate(UopRequest(
            carryingAmountBefore: 1000m, residualValue: 100m,
            unitsUsed: 1500m, remainingUnitsBefore: 10000m,
            inputs: new DepreciationMethodInputs(
                UnitsUsed: 1500m, RemainingUnitsBefore: 10000m,
                RemainingLifeMonths: 1m, DepreciationRate: 9.99m)));

        result.Amount.ShouldBe(135m);
    }

    // ── Rounding, proration, and refusal ─────────────────────────────────────

    [Test]
    public void The_amount_is_rounded_to_two_decimals()
    {
        var result = DepreciationCalculator.Calculate(SlRequest(
            carryingAmountBefore: 100m, residualValue: 0m,
            remainingLifeMonths: 3m,
            from: WindowStart, to: new DateOnly(2026, 1, 31)));

        // 100 × 1/3 = 33.333… → 33.33
        result.Amount.ShouldBe(33.33m);
    }

    [Test]
    public void The_monthly_convention_prorates_while_none_charges_the_whole_window()
    {
        var monthly = DepreciationCalculator.Calculate(SlRequest(
            carryingAmountBefore: 1000m, residualValue: 100m,
            remainingLifeMonths: 12m,
            from: WindowStart, to: new DateOnly(2026, 3, 31),
            convention: AssetProrationConvention.Monthly));

        var none = DepreciationCalculator.Calculate(SlRequest(
            carryingAmountBefore: 1000m, residualValue: 100m,
            remainingLifeMonths: 12m,
            from: WindowStart, to: new DateOnly(2026, 3, 31),
            convention: AssetProrationConvention.None));

        // 900 × 3/12 vs the whole balance with no proration.
        monthly.Amount.ShouldBe(225m);
        none.Amount.ShouldBe(900m);
    }

    [Test]
    public void Calculating_with_a_missing_method_input_throws_instead_of_inventing_one()
    {
        Should.Throw<InvalidOperationException>(() =>
            DepreciationCalculator.Calculate(new DepreciationCalculationRequest(
                Method: AssetDepreciationMethod.StraightLine,
                CalculationFrom: WindowStart,
                CalculationTo: MidYear,
                CarryingAmountBefore: 1000m,
                AccumulatedDepreciationBefore: 0m,
                ResidualValue: 100m,
                Inputs: new DepreciationMethodInputs(DepreciationRate: 0.20m))));
    }

    [Test]
    public void The_result_carries_the_snapshot_the_line_persists()
    {
        var result = DepreciationCalculator.Calculate(new DepreciationCalculationRequest(
            Method: AssetDepreciationMethod.StraightLine,
            CalculationFrom: WindowStart,
            CalculationTo: MidYear,
            CarryingAmountBefore: 1000m,
            AccumulatedDepreciationBefore: 250m,
            ResidualValue: 100m,
            Inputs: new DepreciationMethodInputs(RemainingLifeMonths: 60m),
            ProrationConvention: AssetProrationConvention.Monthly));

        result.CalculationFrom.ShouldBe(WindowStart);
        result.CalculationTo.ShouldBe(MidYear);
        result.CarryingAmountBefore.ShouldBe(1000m);
        result.AccumulatedDepreciationBefore.ShouldBe(250m);
        result.ResidualValue.ShouldBe(100m);
        result.RemainingLifeMonths.ShouldBe(60m);
        result.DepreciationRate.ShouldBeNull();
        result.UnitsUsed.ShouldBeNull();
        result.RemainingUnitsBefore.ShouldBeNull();
        result.ProrationConvention.ShouldBe(AssetProrationConvention.Monthly);
    }

    // ── Month arithmetic the windows are built from ──────────────────────────

    [Test]
    public void Months_between_counts_anniversaries_and_a_partial_trailing_month()
    {
        DepreciationCalculator.MonthsBetween(new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31)).ShouldBe(12);
        DepreciationCalculator.MonthsBetween(new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31)).ShouldBe(1);
        DepreciationCalculator.MonthsBetween(new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 1)).ShouldBe(1);
        DepreciationCalculator.MonthsBetween(new DateOnly(2026, 1, 15), new DateOnly(2026, 2, 15)).ShouldBe(1);
        DepreciationCalculator.MonthsBetween(new DateOnly(2026, 1, 15), new DateOnly(2026, 2, 14)).ShouldBe(1);
        DepreciationCalculator.MonthsBetween(new DateOnly(2026, 1, 1), new DateOnly(2030, 12, 31)).ShouldBe(60);
        DepreciationCalculator.MonthsBetween(new DateOnly(2026, 6, 1), new DateOnly(2026, 5, 31)).ShouldBe(0);
    }

    [Test]
    public void The_stop_date_is_the_day_before_the_life_ends()
    {
        DepreciationCalculator.StopDate(new DateOnly(2026, 1, 1), lifeYears: 5)
            .ShouldBe(new DateOnly(2030, 12, 31));

        DepreciationCalculator.StopDate(new DateOnly(2026, 6, 15), lifeYears: 1)
            .ShouldBe(new DateOnly(2027, 6, 14));
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private static DepreciationCalculationRequest SlRequest(
        decimal carryingAmountBefore,
        decimal residualValue,
        decimal remainingLifeMonths,
        DateOnly from,
        DateOnly to,
        AssetProrationConvention convention = AssetProrationConvention.Monthly,
        DepreciationMethodInputs? inputs = null) =>
        new(
            Method: AssetDepreciationMethod.StraightLine,
            CalculationFrom: from,
            CalculationTo: to,
            CarryingAmountBefore: carryingAmountBefore,
            AccumulatedDepreciationBefore: 0m,
            ResidualValue: residualValue,
            Inputs: inputs ?? new DepreciationMethodInputs(RemainingLifeMonths: remainingLifeMonths),
            ProrationConvention: convention);

    private static DepreciationCalculationRequest DbRequest(
        decimal carryingAmountBefore,
        decimal residualValue,
        decimal rate,
        DateOnly from,
        DateOnly to,
        DepreciationMethodInputs? inputs = null) =>
        new(
            Method: AssetDepreciationMethod.DecliningBalance,
            CalculationFrom: from,
            CalculationTo: to,
            CarryingAmountBefore: carryingAmountBefore,
            AccumulatedDepreciationBefore: 0m,
            ResidualValue: residualValue,
            Inputs: inputs ?? new DepreciationMethodInputs(DepreciationRate: rate),
            ProrationConvention: AssetProrationConvention.Monthly);

    private static DepreciationCalculationRequest UopRequest(
        decimal carryingAmountBefore,
        decimal residualValue,
        decimal unitsUsed,
        decimal remainingUnitsBefore,
        DepreciationMethodInputs? inputs = null) =>
        new(
            Method: AssetDepreciationMethod.UnitsOfProduction,
            CalculationFrom: WindowStart,
            CalculationTo: MidYear,
            CarryingAmountBefore: carryingAmountBefore,
            AccumulatedDepreciationBefore: 0m,
            ResidualValue: residualValue,
            Inputs: inputs ?? new DepreciationMethodInputs(
                UnitsUsed: unitsUsed, RemainingUnitsBefore: remainingUnitsBefore),
            ProrationConvention: AssetProrationConvention.Monthly);
}
