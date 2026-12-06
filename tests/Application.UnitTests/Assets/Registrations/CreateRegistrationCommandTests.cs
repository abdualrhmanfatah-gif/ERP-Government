using ERP_Government.Application.Assets.Registrations.Common;
using ERP_Government.Application.Assets.Registrations.Commands.CreateRegistration;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Models;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets.Registrations;

/// <summary>
/// FR-037, FR-049, FR-041: a registration opens as a draft <see cref="AssetOperation"/>
/// plus its header, a counter account and a document reference are demanded where the
/// contract demands them, and a line declares the cost path or the measurement path —
/// never both, never neither.
/// </summary>
[TestFixture]
public class CreateRegistrationCommandTests
{
    private RegistrationFixture _fixture = null!;

    [SetUp]
    public void SetUp() => _fixture = new RegistrationFixture();

    [TearDown]
    public void TearDown() => _fixture.Dispose();

    [Test]
    public async Task Handle_ValidCommand_CreatesDraftRegistrationWithPeriod()
    {
        var operationId = await _fixture.CreateAsync(
            AssetRegistrationSource.Direct, documentNumber: "DOC-1");

        var operation = await _fixture.Context.AssetOperations
            .SingleAsync(o => o.Id == operationId);
        var header = await _fixture.Context.AssetRegistrations
            .SingleAsync(r => r.AssetOperationId == operationId);

        operation.OperationType.ShouldBe(AssetOperationType.Registration);
        operation.Status.ShouldBe(AssetOperationStatus.Draft);
        operation.FiscalPeriodId.ShouldNotBeNull();

        header.SourceType.ShouldBe(AssetRegistrationSource.Direct);
        header.AccountingMode.ShouldBe(AccountingMode.CreateEntry);
        header.CounterAccountId.ShouldBe(_fixture.CounterAccount.Id);
        header.DocumentNumber.ShouldBe("DOC-1");
    }

    [Test]
    public async Task CreateEntryWithoutCounterAccount_Fails()
    {
        var result = await _fixture.CreateHandler.Handle(
            new CreateRegistrationCommand(
                RegistrationFixture.OperationDate,
                AssetRegistrationSource.Direct,
                AccountingMode.CreateEntry,
                CounterAccountId: null,
                DocumentNumber: "DOC-1",
                Notes: null),
            CancellationToken.None);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.RegistrationCounterAccountRequired);
        result.Category.ShouldBe(ErrorCategory.Validation);
    }

    [Test]
    public async Task CreateEntryWithUnknownCounterAccount_Fails()
    {
        var result = await _fixture.CreateHandler.Handle(
            new CreateRegistrationCommand(
                RegistrationFixture.OperationDate,
                AssetRegistrationSource.Direct,
                AccountingMode.CreateEntry,
                CounterAccountId: 99_999,
                DocumentNumber: "DOC-1",
                Notes: null),
            CancellationToken.None);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.RegistrationCounterAccountRequired);
        result.Category.ShouldBe(ErrorCategory.NotFound);
    }

    [Test]
    public async Task DirectWithoutDocumentNumber_Fails()
    {
        var result = await _fixture.CreateHandler.Handle(
            new CreateRegistrationCommand(
                RegistrationFixture.OperationDate,
                AssetRegistrationSource.Direct,
                AccountingMode.LinkExistingEntry,
                CounterAccountId: null,
                DocumentNumber: "   ",
                Notes: null),
            CancellationToken.None);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.RegistrationDocumentRequired);
    }

    [Test]
    public void CostPath_BothPaths_Fails()
    {
        var result = RegistrationRules.CostPath(purchaseCost: 100m, additionalCosts: 10m, measurementAmount: 100m);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.RegistrationCostPathConflict);
        result.Target.ShouldBe(nameof(AssetRegistrationLine.MeasurementAmount));
    }

    [Test]
    public void CostPath_NeitherPath_Fails()
    {
        var result = RegistrationRules.CostPath(purchaseCost: null, additionalCosts: 0m, measurementAmount: null);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.RegistrationCostPathConflict);
        result.Target.ShouldBe(nameof(AssetRegistrationLine.PurchaseCost));
    }

    [Test]
    public void CostPath_PurchaseCostOnly_Succeeds() =>
        AssertSinglePathSucceeds(purchaseCost: 1000m, additionalCosts: 0m, measurementAmount: null);

    [Test]
    public void CostPath_AdditionalCostsOnly_Succeeds() =>
        AssertSinglePathSucceeds(purchaseCost: null, additionalCosts: 50m, measurementAmount: null);

    [Test]
    public void CostPath_MeasurementOnly_Succeeds() =>
        AssertSinglePathSucceeds(purchaseCost: null, additionalCosts: 0m, measurementAmount: 1000m);

    private static void AssertSinglePathSucceeds(
        decimal? purchaseCost, decimal additionalCosts, decimal? measurementAmount)
    {
        var result = RegistrationRules.CostPath(purchaseCost, additionalCosts, measurementAmount);

        result.Succeeded.ShouldBeTrue();
    }
}
