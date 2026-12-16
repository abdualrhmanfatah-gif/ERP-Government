using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Assets.Services;
using ERP_Government.Domain.Common;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets.Depreciation;

/// <summary>
/// FR-079, FR-080, FR-081: the readiness window and the policy stop date bound the
/// effective calculation window, effective periods of one asset may not overlap,
/// and the depreciable balance caps what may be charged.
/// </summary>
[TestFixture]
public class DepreciationBoundaryTests
{
    // ── The readiness window and the policy stop (FR-079) ────────────────────

    [Test]
    public void An_asset_that_is_not_ready_for_use_yields_no_window()
    {
        var asset = AssetWithDates(
            availableForUseDate: null,
            depreciationStartDate: null,
            usefulLifeYears: 5);

        DepreciationEligibilityFilter.EffectiveWindow(
            asset, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31)).ShouldBeNull();
    }

    [Test]
    public void A_period_entirely_before_the_ready_date_yields_no_window()
    {
        var asset = AssetWithDates(
            availableForUseDate: new DateOnly(2026, 6, 15),
            depreciationStartDate: null,
            usefulLifeYears: 1);

        DepreciationEligibilityFilter.EffectiveWindow(
            asset, new DateOnly(2026, 1, 1), new DateOnly(2026, 5, 31)).ShouldBeNull();
    }

    [Test]
    public void A_period_entirely_after_the_policy_stop_date_yields_no_window()
    {
        // Ready 2026-01-01 with a one-year life stops on 2026-12-31 (FR-079).
        var asset = AssetWithDates(
            availableForUseDate: new DateOnly(2026, 1, 1),
            depreciationStartDate: null,
            usefulLifeYears: 1);

        DepreciationEligibilityFilter.EffectiveWindow(
            asset, new DateOnly(2027, 1, 1), new DateOnly(2027, 12, 31)).ShouldBeNull();
    }

    [Test]
    public void The_window_is_intersected_with_the_period_it_runs_inside()
    {
        var asset = AssetWithDates(
            availableForUseDate: new DateOnly(2026, 6, 15),
            depreciationStartDate: null,
            usefulLifeYears: 1);

        var window = DepreciationEligibilityFilter.EffectiveWindow(
            asset, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));

        window.ShouldNotBeNull();
        window.Value.From.ShouldBe(new DateOnly(2026, 6, 15));
        window.Value.To.ShouldBe(new DateOnly(2026, 12, 31));
    }

    [Test]
    public void The_window_starts_at_the_policy_start_date_not_the_ready_date()
    {
        // FR-079: depreciation may not start before the ready date, and the policy
        // start (DepreciationStartDate) may hold it back further still.
        var asset = AssetWithDates(
            availableForUseDate: new DateOnly(2026, 1, 15),
            depreciationStartDate: new DateOnly(2026, 3, 1),
            usefulLifeYears: 5);

        var window = DepreciationEligibilityFilter.EffectiveWindow(
            asset, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));

        window.ShouldNotBeNull();
        window.Value.From.ShouldBe(new DateOnly(2026, 3, 1));
    }

    [Test]
    public void The_stop_date_falls_back_to_the_group_default_life()
    {
        var asset = AssetWithDates(
            availableForUseDate: new DateOnly(2026, 1, 1),
            depreciationStartDate: null,
            usefulLifeYears: null,
            groupDefaultUsefulLifeYears: 1);

        var window = DepreciationEligibilityFilter.EffectiveWindow(
            asset, new DateOnly(2027, 1, 1), new DateOnly(2027, 12, 31));

        window.ShouldBeNull();

        var inside = DepreciationEligibilityFilter.EffectiveWindow(
            asset, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));
        inside.ShouldNotBeNull();
        inside.Value.To.ShouldBe(new DateOnly(2026, 12, 31));
    }

    [Test]
    public void An_asset_without_any_life_yields_no_window()
    {
        var asset = AssetWithDates(
            availableForUseDate: new DateOnly(2026, 1, 1),
            depreciationStartDate: null,
            usefulLifeYears: null,
            groupDefaultUsefulLifeYears: null);

        DepreciationEligibilityFilter.EffectiveWindow(
            asset, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31)).ShouldBeNull();
    }

    [Test]
    public void The_window_is_clipped_at_the_stop_date_from_within_the_life()
    {
        // Ready 2026-01-01, five years → stop 2030-12-31; a run spanning 2030–2031
        // must stop at the stop date rather than running past it.
        var asset = AssetWithDates(
            availableForUseDate: new DateOnly(2026, 1, 1),
            depreciationStartDate: null,
            usefulLifeYears: 5);

        var window = DepreciationEligibilityFilter.EffectiveWindow(
            asset, new DateOnly(2030, 1, 1), new DateOnly(2031, 12, 31));

        window.ShouldNotBeNull();
        window.Value.From.ShouldBe(new DateOnly(2030, 1, 1));
        window.Value.To.ShouldBe(new DateOnly(2030, 12, 31));
    }

    // ── The remaining life the straight-line input is built from ─────────────

    [Test]
    public void The_remaining_life_is_counted_from_the_window_start_to_the_stop_date()
    {
        var asset = AssetWithDates(
            availableForUseDate: new DateOnly(2026, 1, 1),
            depreciationStartDate: null,
            usefulLifeYears: 5);

        DepreciationCalculator.RemainingLifeMonths(asset, new DateOnly(2026, 1, 1)).ShouldBe(60m);
        DepreciationCalculator.RemainingLifeMonths(asset, new DateOnly(2028, 1, 1)).ShouldBe(36m);
    }

    [Test]
    public void The_remaining_life_uses_the_group_default_when_the_asset_has_none()
    {
        var asset = AssetWithDates(
            availableForUseDate: new DateOnly(2026, 1, 1),
            depreciationStartDate: null,
            usefulLifeYears: null,
            groupDefaultUsefulLifeYears: 2);

        DepreciationCalculator.RemainingLifeMonths(asset, new DateOnly(2026, 1, 1)).ShouldBe(24m);
    }

    [Test]
    public void The_remaining_life_is_null_when_no_life_is_configured()
    {
        var asset = AssetWithDates(
            availableForUseDate: new DateOnly(2026, 1, 1),
            depreciationStartDate: null,
            usefulLifeYears: null,
            groupDefaultUsefulLifeYears: null);

        DepreciationCalculator.RemainingLifeMonths(asset, new DateOnly(2026, 1, 1)).ShouldBeNull();
    }

    // ── Non-overlapping effective periods (FR-080) ───────────────────────────

    [Test]
    public void Windows_that_share_days_overlap_and_windows_that_do_not_do_not()
    {
        var janToMar = (new DateOnly(2026, 1, 1), new DateOnly(2026, 3, 31));
        var febToApr = (new DateOnly(2026, 2, 1), new DateOnly(2026, 4, 30));
        var aprToJun = (new DateOnly(2026, 4, 1), new DateOnly(2026, 6, 30));
        var february = (new DateOnly(2026, 2, 1), new DateOnly(2026, 2, 28));

        DepreciationEligibilityFilter.Overlaps(
            janToMar.Item1, janToMar.Item2, febToApr.Item1, febToApr.Item2).ShouldBeTrue();
        DepreciationEligibilityFilter.Overlaps(
            janToMar.Item1, janToMar.Item2, aprToJun.Item1, aprToJun.Item2).ShouldBeFalse();

        // A day counted by both windows is still an overlap.
        DepreciationEligibilityFilter.Overlaps(
            new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31),
            new DateOnly(2026, 1, 31), new DateOnly(2026, 2, 28)).ShouldBeTrue();

        // Contiguous windows that share no day do not overlap.
        DepreciationEligibilityFilter.Overlaps(
            new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31),
            new DateOnly(2026, 2, 1), new DateOnly(2026, 2, 28)).ShouldBeFalse();

        DepreciationEligibilityFilter.Overlaps(
            february.Item1, february.Item2, february.Item1, february.Item2).ShouldBeTrue();
    }

    // ── Eligibility: skip, never fail (FR-083), and the balance cap (FR-081) ─

    [Test]
    public void A_non_depreciable_or_inactive_asset_is_not_eligible()
    {
        var valuation = Valuation(gross: 1000m, accumulatedDepreciation: 0m);

        var good = EligibleAsset();
        DepreciationEligibilityFilter.IsEligible(good, valuation).ShouldBeTrue();

        good.AssetGroup!.IsDepreciable = false;
        DepreciationEligibilityFilter.IsEligible(good, valuation).ShouldBeFalse();

        good.AssetGroup.IsDepreciable = true;
        good.IsActive = false;
        DepreciationEligibilityFilter.IsEligible(good, valuation).ShouldBeFalse();

        good.IsActive = true;
        good.Status = AssetAssetStatus.UnderMaintenance;
        DepreciationEligibilityFilter.IsEligible(good, valuation).ShouldBeFalse();
    }

    [Test]
    public void An_asset_whose_balance_is_fully_depreciated_is_not_eligible()
    {
        var asset = EligibleAsset();

        // Gross 1000 with a 10% residual leaves a depreciable balance of 900.
        DepreciationEligibilityFilter.IsEligible(
            asset, Valuation(gross: 1000m, accumulatedDepreciation: 899m)).ShouldBeTrue();

        DepreciationEligibilityFilter.IsEligible(
            asset, Valuation(gross: 1000m, accumulatedDepreciation: 900m)).ShouldBeFalse();

        DepreciationEligibilityFilter.IsEligible(
            asset, Valuation(gross: 1000m, accumulatedDepreciation: 950m)).ShouldBeFalse();
    }

    [Test]
    public void An_asset_without_a_recognised_gross_amount_is_not_eligible()
    {
        var asset = EligibleAsset();

        DepreciationEligibilityFilter.IsEligible(
            asset, Valuation(gross: 0m, accumulatedDepreciation: 0m)).ShouldBeFalse();
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private static Asset AssetWithDates(
        DateOnly? availableForUseDate,
        DateOnly? depreciationStartDate,
        int? usefulLifeYears,
        int? groupDefaultUsefulLifeYears = 5)
    {
        var group = new AssetGroup
        {
            Code = "GRP-001",
            Name = "معدات",
            AssetCategory = "أجهزة",
            IsActive = true,
            IsDepreciable = true,
            DefaultUsefulLifeYears = groupDefaultUsefulLifeYears,
            ResidualValuePercentage = 10m
        };

        return new Asset
        {
            Code = "AST-001",
            Name = "حاسب",
            Status = AssetAssetStatus.Active,
            IsActive = true,
            AssetGroup = group,
            AvailableForUseDate = availableForUseDate,
            DepreciationStartDate = depreciationStartDate,
            UsefulLifeYears = usefulLifeYears
        };
    }

    private static Asset EligibleAsset() => AssetWithDates(
        availableForUseDate: new DateOnly(2026, 1, 1),
        depreciationStartDate: null,
        usefulLifeYears: 5);

    private static AssetValuation Valuation(decimal gross, decimal accumulatedDepreciation) =>
        new(
            HasRecognizedSource: gross > 0m,
            RegistrationSource: null,
            InitialRecognitionDate: new DateOnly(2026, 1, 1),
            BaseCurrencyId: 1,
            GrossRegistrationAmount: gross,
            NetCostAddition: 0m,
            NetRevaluation: 0m,
            AccumulatedDepreciation: accumulatedDepreciation,
            AccumulatedImpairment: 0m,
            CurrentValue: gross - accumulatedDepreciation,
            LastDepreciationDate: null,
            IsFullyDepreciated: false,
            HasPendingPosting: false);
}
