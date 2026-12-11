using ERP_Government.Application.Assets.Impairments.Commands.AddImpairmentLine;
using ERP_Government.Application.Assets.Revaluations.Commands.AddRevaluationLine;
using ERP_Government.Application.Assets.Registrations.Common;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using FluentValidation;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets.Registrations;

/// <summary>
/// FR-103 and FR-108 (R23): every basis amount is refused when negative, the
/// opening accumulators cannot exceed the recognised gross, and the signed
/// fields stay exempt — the rules stated once, tested once.
/// </summary>
[TestFixture]
public class RegistrationAmountRulesTests
{
    [TestCaseSource(nameof(EachNegativeFieldIsRefusedCases))]
    public void A_negative_basis_field_is_refused(
        decimal? purchaseCost, decimal additionalCosts, decimal? measurementAmount,
        decimal accumulatedDepreciation, decimal accumulatedImpairment,
        decimal? residualValue)
    {
        var result = RegistrationRules.NonNegativeAmounts(
            purchaseCost, additionalCosts, measurementAmount,
            accumulatedDepreciation, accumulatedImpairment, residualValue);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe("Assets.RegistrationNegativeAmount");
    }

    public static IEnumerable<TestCaseData> EachNegativeFieldIsRefusedCases => new[]
    {
        new TestCaseData(-1m, 0m, null, 0m, 0m, null)
            .SetName("purchase cost"),
        new TestCaseData(null, -1m, null, 0m, 0m, null)
            .SetName("additional costs"),
        new TestCaseData(null, 0m, -1m, 0m, 0m, null)
            .SetName("measurement amount"),
        new TestCaseData(null, 0m, null, -1m, 0m, null)
            .SetName("accumulated depreciation"),
        new TestCaseData(null, 0m, null, 0m, -1m, null)
            .SetName("accumulated impairment"),
        new TestCaseData(null, 0m, null, 0m, 0m, -1m)
            .SetName("residual value"),
    };

    [Test]
    public void Every_positive_basis_is_accepted()
    {
        var result = RegistrationRules.NonNegativeAmounts(
            purchaseCost: 500m, additionalCosts: 25m, measurementAmount: null,
            accumulatedDepreciation: 100m, accumulatedImpairment: 10m,
            residualValueBaseAmount: 5m);

        result.Succeeded.ShouldBeTrue();
    }

    [Test]
    public void Accumulators_over_the_gross_are_refused()
    {
        var result = RegistrationRules.AccumulatorBounds(
            purchaseCost: 500m, additionalCosts: 25m,
            accumulatedDepreciation: 600m, accumulatedImpairment: 0m);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe("Assets.RegistrationAccumulatorExceedsCost");
    }

    [Test]
    public void Accumulators_exactly_on_the_gross_are_accepted()
    {
        var result = RegistrationRules.AccumulatorBounds(
            purchaseCost: 500m, additionalCosts: 25m,
            accumulatedDepreciation: 500m, accumulatedImpairment: 25m);

        result.Succeeded.ShouldBeTrue();
    }

    [Test]
    public void The_measurement_path_offers_no_gross_bound()
    {
        var result = RegistrationRules.AccumulatorBounds(
            purchaseCost: null, additionalCosts: 0m,
            accumulatedDepreciation: 300m, accumulatedImpairment: 200m);

        result.Succeeded.ShouldBeTrue();
    }

    // DEP-042: the acquisition type selects the path; no user path selector.
    [Test]
    public void Purchase_refuses_the_valuation_amount() =>
        AssertAcquisitionPathFails(AssetAcquisitionType.Purchase, 100m, 0m, 10m,
            nameof(AssetRegistrationLine.MeasurementAmount));

    [Test]
    public void Non_purchase_refuses_cost_fields() =>
        AssertAcquisitionPathFails(AssetAcquisitionType.Grant, 100m, 0m, 10m,
            nameof(AssetRegistrationLine.PurchaseCost));

    [Test]
    public void Non_purchase_requires_the_valuation_amount() =>
        AssertAcquisitionPathFails(AssetAcquisitionType.Transfer, null, 0m, null,
            nameof(AssetRegistrationLine.MeasurementAmount));

    [Test]
    public void Non_purchase_accepts_only_the_valuation_amount()
    {
        var result = RegistrationRules.AcquisitionPath(
            AssetAcquisitionType.SelfConstructed, null, 0m, 10m);

        result.Succeeded.ShouldBeTrue();
    }

    [Test]
    public void Purchase_accepts_only_the_cost_path()
    {
        var result = RegistrationRules.AcquisitionPath(
            AssetAcquisitionType.Purchase, 100m, 5m, null);

        result.Succeeded.ShouldBeTrue();
    }

    private static void AssertAcquisitionPathFails(
        AssetAcquisitionType acquisitionType,
        decimal? purchaseCost,
        decimal additionalCosts,
        decimal? measurementAmount,
        string target)
    {
        var result = RegistrationRules.AcquisitionPath(
            acquisitionType, purchaseCost, additionalCosts, measurementAmount);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe("Assets.RegistrationCostPathConflict");
        result.Target.ShouldBe(target);
    }
}

[TestFixture]
public class ValuationAmountValidatorTests
{
    [Test]
    public void Revaluation_refuses_a_negative_new_snapshot()
    {
        var validator = new AddRevaluationLineCommandValidator();

        foreach (var command in new[]
                 {
                     new AddRevaluationLineCommand(1, 1, -1m, 0m, 0m, -1m),
                     new AddRevaluationLineCommand(1, 1, 100m, -1m, 0m, 99m),
                     new AddRevaluationLineCommand(1, 1, 100m, 0m, -1m, 99m),
                     new AddRevaluationLineCommand(1, 1, 100m, 0m, 0m, -1m),
                 })
        {
            var result = validator.Validate(command);
            result.IsValid.ShouldBeFalse();
        }
    }

    [Test]
    public void Revaluation_accepts_a_non_negative_snapshot()
    {
        var validator = new AddRevaluationLineCommandValidator();

        var result = validator.Validate(
            new AddRevaluationLineCommand(1, 1, 100m, 5m, 5m, 90m));

        result.IsValid.ShouldBeTrue();
    }

    [Test]
    public void Impairment_refuses_negative_amount_fields()
    {
        var validator = new AddImpairmentLineCommandValidator();

        var recoverable = validator.Validate(
            new AddImpairmentLineCommand(1, 1, 10m, -1m, null, "سبب"));
        recoverable.IsValid.ShouldBeFalse();
        recoverable.Errors.ShouldContain(e =>
            e.PropertyName == nameof(AddImpairmentLineCommand.RecoverableAmount));

        var ceiling = validator.Validate(
            new AddImpairmentLineCommand(1, 1, 10m, 100m, -1m, "سبب"));
        ceiling.IsValid.ShouldBeFalse();
        ceiling.Errors.ShouldContain(e =>
            e.PropertyName == nameof(AddImpairmentLineCommand.RecoveryCeiling));
    }

    [Test]
    public void Impairment_accepts_non_negative_amount_fields()
    {
        var validator = new AddImpairmentLineCommandValidator();

        var result = validator.Validate(
            new AddImpairmentLineCommand(1, 1, 10m, 50m, 100m, "سبب"));

        result.IsValid.ShouldBeTrue();
    }
}
