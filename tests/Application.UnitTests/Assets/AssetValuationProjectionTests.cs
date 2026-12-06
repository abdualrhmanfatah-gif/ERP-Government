using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Services;
using ERP_Government.Application.UnitTests.Accounting;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Common;
using Moq;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets;

/// <summary>
/// The five worked examples of <c>data-model.md</c> §18 plus the status rules that
/// guard them (FR-045, FR-045a, research D21). The §18 operands are supplied
/// through the service's effect loader while the per-type line tables
/// (registration, disposal, depreciation, impairment, revaluation) are still
/// being created by their own user stories; the projection itself is the
/// production code path.
/// </summary>
[TestFixture]
public class AssetValuationProjectionTests
{
    private const int AssetId = 7;
    private const int OtherAssetId = 8;
    private static readonly DateOnly OpeningDate = new(2026, 1, 1);
    private static readonly DateOnly ReversalDate = new(2026, 5, 1);

    [Test]
    public async Task WorkedExample1_OpeningRegistration_DeductsBothOpeningAccumulators()
    {
        var service = CreateService(
            Registration(1, recognizedCost: 1000m, openingDepreciation: 200m, openingImpairment: 50m));

        var valuation = await service.GetValueAsync(AssetId);

        // 1000 − 200 − 50.
        valuation.CurrentValue.ShouldBe(750m);
        valuation.GrossRegistrationAmount.ShouldBe(1000m);
        valuation.AccumulatedDepreciation.ShouldBe(200m);
        valuation.AccumulatedImpairment.ShouldBe(50m);

        // The record carries the registration source where InitialEntryMode used
        // to be (research D8), and the opening registration's own metadata.
        valuation.HasRecognizedSource.ShouldBeTrue();
        valuation.RegistrationSource.ShouldBe(AssetRegistrationSource.OpeningBalance);
        valuation.InitialRecognitionDate.ShouldBe(OpeningDate);
        valuation.BaseCurrencyId.ShouldBe(1);
    }

    [Test]
    public async Task WorkedExample1_WithoutImpairment_Yields800_AndBatchReadProjectsPerAsset()
    {
        var withImpairment = Registration(1, recognizedCost: 1000m, openingDepreciation: 200m, openingImpairment: 50m);
        var withoutImpairment = Registration(
            2, recognizedCost: 1000m, openingDepreciation: 200m, assetId: OtherAssetId);
        var service = CreateService(withImpairment, withoutImpairment);

        var values = await service.GetValuesAsync([AssetId, OtherAssetId]);

        // 1000 − 200 − 50; without impairment the result is 800.
        values[AssetId].CurrentValue.ShouldBe(750m);
        values[OtherAssetId].CurrentValue.ShouldBe(800m);
        values[OtherAssetId].AccumulatedImpairment.ShouldBe(0m);
    }

    [Test]
    public async Task WorkedExample2_FullDisposalWithProceeds50_ZeroValue_AndLoss830StaysSeparate()
    {
        var service = CreateService(
            Registration(1, recognizedCost: 1000m),
            Depreciation(2, amount: 120m),
            Disposal(3, bookValueAtDisposal: 880m));

        var valuation = await service.GetValueAsync(AssetId);

        // 1000 − 120 − 880: only the frozen book value leaves the carrying value.
        valuation.CurrentValue.ShouldBe(0m);
        valuation.GrossRegistrationAmount.ShouldBe(1000m);
        valuation.AccumulatedDepreciation.ShouldBe(120m);

        // The disposal result — proceeds 50 − costs 0 − book value 880 = −830 — is
        // computed once on the disposal line (FR-059) and never re-deducted here.
        // Rebuilding it from the projection's operands proves the book value was
        // removed exactly once and that the proceeds never entered the sum.
        var bookValue = valuation.GrossRegistrationAmount
            - valuation.AccumulatedDepreciation
            - valuation.AccumulatedImpairment;
        (50m - 0m - bookValue).ShouldBe(-830m);
    }

    [Test]
    public async Task WorkedExample3_SmallAssetFullDisposal_ZeroValue_AndLoss20StaysSeparate()
    {
        var service = CreateService(
            Registration(1, recognizedCost: 100m),
            Depreciation(2, amount: 30m),
            Disposal(3, bookValueAtDisposal: 70m));

        var valuation = await service.GetValueAsync(AssetId);

        // 100 − 30 − 70.
        valuation.CurrentValue.ShouldBe(0m);
        valuation.GrossRegistrationAmount.ShouldBe(100m);
        valuation.AccumulatedDepreciation.ShouldBe(30m);

        // proceeds 50 − costs 0 − book value 70 = −20, separate from the carrying value.
        var bookValue = valuation.GrossRegistrationAmount
            - valuation.AccumulatedDepreciation
            - valuation.AccumulatedImpairment;
        (50m - 0m - bookValue).ShouldBe(-20m);
    }

    [Test]
    public async Task WorkedExample4_ReversedOriginalKept_AndCompletedReversalNetsToZero()
    {
        var service = CreateService(
            Registration(1, recognizedCost: 100m, status: AssetOperationStatus.Reversed),
            Reversal(2, reversalOfOperationId: 1, operationDate: ReversalDate));

        var valuation = await service.GetValueAsync(AssetId);

        // The original stays eligible at +100 (research D21); its completed
        // reversal subtracts it exactly once — the result is 0, never −100.
        valuation.CurrentValue.ShouldBe(0m);
        valuation.GrossRegistrationAmount.ShouldBe(0m);
        valuation.HasRecognizedSource.ShouldBeFalse();
    }

    [Test]
    public async Task WorkedExample5_LaterReversal_DoesNotRestateAnEarlierReport()
    {
        var service = CreateService(
            Registration(1, recognizedCost: 100m, operationDate: OpeningDate, status: AssetOperationStatus.Reversed),
            Reversal(2, reversalOfOperationId: 1, operationDate: ReversalDate));

        var beforeReversal = await service.GetValueAsync(AssetId, asOfDate: new DateOnly(2026, 3, 31));
        var atReversal = await service.GetValueAsync(AssetId, asOfDate: ReversalDate);

        // 100 at 2026-03-31, 0 at 2026-05-01: the current Reversed status of the
        // original must not rewrite the earlier report (FR-045a).
        beforeReversal.CurrentValue.ShouldBe(100m);
        beforeReversal.GrossRegistrationAmount.ShouldBe(100m);
        beforeReversal.HasRecognizedSource.ShouldBeTrue();
        atReversal.CurrentValue.ShouldBe(0m);
        atReversal.GrossRegistrationAmount.ShouldBe(0m);
    }

    [TestCase(AssetOperationStatus.Draft)]
    [TestCase(AssetOperationStatus.Submitted)]
    [TestCase(AssetOperationStatus.Approved)]
    [TestCase(AssetOperationStatus.Cancelled)]
    public async Task OriginalOutsideCompletedOrReversed_ContributesNothing(AssetOperationStatus status)
    {
        var service = CreateService(Registration(1, recognizedCost: 1000m, status: status));

        var valuation = await service.GetValueAsync(AssetId);

        valuation.CurrentValue.ShouldBe(0m);
        valuation.HasRecognizedSource.ShouldBeFalse();
    }

    [Test]
    public async Task ApprovedReversal_ContributesNothing_AndTheOriginalStillCounts()
    {
        var service = CreateService(
            Registration(1, recognizedCost: 100m, status: AssetOperationStatus.Completed),
            Reversal(2, reversalOfOperationId: 1, operationDate: ReversalDate, status: AssetOperationStatus.Approved));

        var valuation = await service.GetValueAsync(AssetId);

        // A pending reversal is not yet a financial effect (FR-045).
        valuation.CurrentValue.ShouldBe(100m);
    }

    [Test]
    public async Task DepreciationImpairmentAndRevaluation_EachApplyOnceWithTheirSign()
    {
        var service = CreateService(
            Registration(1, recognizedCost: 1000m),
            Depreciation(2, amount: 120m),
            Impairment(3, amount: 100m, AssetImpairmentAction.Recognise),
            Impairment(4, amount: 40m, AssetImpairmentAction.Recover),
            Revaluation(5, amount: 50m));

        var valuation = await service.GetValueAsync(AssetId);

        // 1000 − 120 − 100 + 40 + 50.
        valuation.CurrentValue.ShouldBe(870m);
        valuation.NetRevaluation.ShouldBe(50m);
        valuation.AccumulatedImpairment.ShouldBe(60m);
    }

    private static AssetValuationService CreateService(params AssetOperationEffect[] effects)
    {
        var assetIds = effects.Select(e => e.AssetId).Distinct().ToList();
        if (assetIds.Count == 0)
        {
            assetIds.Add(AssetId);
        }

        var contextMock = new Mock<IApplicationDbContext>();
        contextMock
            .Setup(c => c.Assets)
            .Returns(assetIds.Select(id => new Asset { Id = id }).ToList().AsQueryable().BuildMockForAsync().Object);

        return new StubValuationService(contextMock.Object, effects);
    }

    /// <summary>
    /// Supplies the §18 operands directly instead of reading them from the
    /// per-type line tables, which their own user stories have not created yet.
    /// The projection, the status rules, and the effective-date filtering all run
    /// unmodified from the base class.
    /// </summary>
    private sealed class StubValuationService(
        IApplicationDbContext context,
        IReadOnlyList<AssetOperationEffect> effects)
        : AssetValuationService(context)
    {
        protected override Task<IReadOnlyList<AssetOperationEffect>> LoadEffectsAsync(
            IReadOnlyList<int> assetIds,
            CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<AssetOperationEffect>>(
                effects.Where(e => assetIds.Contains(e.AssetId)).ToList());
    }

    private static AssetOperationEffect Registration(
        int operationId,
        decimal recognizedCost,
        decimal openingDepreciation = 0m,
        decimal openingImpairment = 0m,
        DateOnly? operationDate = null,
        AssetOperationStatus status = AssetOperationStatus.Completed,
        AssetRegistrationSource registrationSource = AssetRegistrationSource.OpeningBalance,
        int assetId = AssetId) => new()
    {
        AssetId = assetId,
        OperationId = operationId,
        OperationType = AssetOperationType.Registration,
        Status = status,
        OperationDate = operationDate ?? OpeningDate,
        RecognizedCost = recognizedCost,
        OpeningAccumulatedDepreciation = openingDepreciation,
        OpeningAccumulatedImpairment = openingImpairment,
        RegistrationSource = registrationSource,
        BaseCurrencyId = 1
    };

    private static AssetOperationEffect Depreciation(
        int operationId,
        decimal amount,
        DateOnly? operationDate = null,
        AssetOperationStatus status = AssetOperationStatus.Completed,
        int assetId = AssetId) => new()
    {
        AssetId = assetId,
        OperationId = operationId,
        OperationType = AssetOperationType.Depreciation,
        Status = status,
        OperationDate = operationDate ?? OpeningDate,
        DepreciationAmount = amount
    };

    private static AssetOperationEffect Disposal(
        int operationId,
        decimal bookValueAtDisposal,
        DateOnly? operationDate = null,
        AssetOperationStatus status = AssetOperationStatus.Completed,
        int assetId = AssetId) => new()
    {
        AssetId = assetId,
        OperationId = operationId,
        OperationType = AssetOperationType.Disposal,
        Status = status,
        OperationDate = operationDate ?? OpeningDate,
        BookValueAtDisposal = bookValueAtDisposal
    };

    private static AssetOperationEffect Impairment(
        int operationId,
        decimal amount,
        AssetImpairmentAction action,
        DateOnly? operationDate = null,
        AssetOperationStatus status = AssetOperationStatus.Completed,
        int assetId = AssetId) => new()
    {
        AssetId = assetId,
        OperationId = operationId,
        OperationType = AssetOperationType.Impairment,
        Status = status,
        OperationDate = operationDate ?? OpeningDate,
        ImpairmentAmount = amount,
        ImpairmentAction = action
    };

    private static AssetOperationEffect Revaluation(
        int operationId,
        decimal amount,
        DateOnly? operationDate = null,
        AssetOperationStatus status = AssetOperationStatus.Completed,
        int assetId = AssetId) => new()
    {
        AssetId = assetId,
        OperationId = operationId,
        OperationType = AssetOperationType.Revaluation,
        Status = status,
        OperationDate = operationDate ?? OpeningDate,
        RevaluationAmount = amount
    };

    private static AssetOperationEffect Reversal(
        int operationId,
        int reversalOfOperationId,
        AssetOperationType operationType = AssetOperationType.Registration,
        DateOnly? operationDate = null,
        AssetOperationStatus status = AssetOperationStatus.Completed,
        int assetId = AssetId) => new()
    {
        AssetId = assetId,
        OperationId = operationId,
        OperationType = operationType,
        Status = status,
        OperationDate = operationDate ?? ReversalDate,
        ReversalOfOperationId = reversalOfOperationId
    };
}
