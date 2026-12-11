using ERP_Government.Application.Assets.Registrations.Commands.AddRegistrationLine;
using ERP_Government.Application.Assets.Registrations.Commands.ExecuteRegistration;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets.Registrations;

/// <summary>
/// R28 / FR-042: every source price is stored in the source's own unit, while a
/// receipt line is one base unit — so the historical cost derived from the source
/// is normalised by the unit conversion before it charges the card: a carton
/// movement holding twelve units and costing 120 charges 10 per card, never 120.
/// </summary>
[TestFixture]
public class RegistrationDerivedCostTests
{
    private RegistrationFixture _world = null!;

    [SetUp]
    public void SetUp() => _world = new RegistrationFixture();

    [TearDown]
    public void TearDown() => _world.Dispose();

    [Test]
    public async Task AReceiptLineBoundRegistration_DerivesTheCostPerBaseUnit()
    {
        var receiptLineId = await _world.SeedReceiptLineAsync();
        var operationId = await _world.CreateAsync(AssetRegistrationSource.Receipt);

        var add = await _world.AddLineHandler.Handle(
            new AddRegistrationLineCommand(
                operationId,
                AssetId: _world.Asset.Id,
                SourceAssetReceiptLineId: receiptLineId,
                SourceCountLineId: null,
                AssetGroupId: null,
                AssetAcquisitionType.Purchase,
                RegistrationFixture.OperationDate,
                SourcePartyId: null,
                DocumentNumber: null,
                PurchaseCost: null,
                AdditionalCosts: 0m,
                MeasurementAmount: null,
                AccumulatedDepreciation: 0m,
                AccumulatedImpairment: 0m,
                ResidualValueBaseAmount: null,
                AvailableForUseDate: null,
                Notes: null),
            CancellationToken.None);

        add.Succeeded.ShouldBeTrue(add.Message);

        var line = await _world.Context.AssetRegistrationLines
            .AsNoTracking().SingleAsync(l => l.Id == add.Value);
        line.PurchaseCost.ShouldBe(10m);
    }

    [Test]
    public async Task APurchaseLine_IgnoresTheCallerCostAndUsesTheReceiptCost()
    {
        var receiptLineId = await _world.SeedReceiptLineAsync();
        var operationId = await _world.CreateAsync(AssetRegistrationSource.Receipt);

        var add = await _world.AddLineHandler.Handle(
            new AddRegistrationLineCommand(
                operationId,
                AssetId: _world.Asset.Id,
                SourceAssetReceiptLineId: receiptLineId,
                SourceCountLineId: null,
                AssetGroupId: null,
                AssetAcquisitionType.Purchase,
                RegistrationFixture.OperationDate,
                SourcePartyId: null,
                DocumentNumber: null,
                PurchaseCost: 500m,
                AdditionalCosts: 0m,
                MeasurementAmount: null,
                AccumulatedDepreciation: 0m,
                AccumulatedImpairment: 0m,
                ResidualValueBaseAmount: null,
                AvailableForUseDate: null,
                Notes: null),
            CancellationToken.None);

        add.Succeeded.ShouldBeTrue(add.Message);
        var line = await _world.Context.AssetRegistrationLines
            .AsNoTracking().SingleAsync(l => l.Id == add.Value);
        // DEP-042: the receipt operation owns purchase facts, not the caller.
        line.PurchaseCost.ShouldBe(10m);
    }

    [Test]
    public async Task APurchaseLine_WithoutReceipt_DerivesDocumentFactsFromTheHeader()
    {
        var operationId = await _world.CreateAsync();
        var lineId = await _world.AddLineAsync(operationId, assetId: _world.Asset.Id);

        var line = await _world.Context.AssetRegistrationLines
            .AsNoTracking().SingleAsync(l => l.Id == lineId);
        // DEP-042: no receipt exists, so the registration header supplies these.
        line.AcquisitionDate.ShouldBe(RegistrationFixture.OperationDate);
        line.DocumentNumber.ShouldBe("DOC-1");
        line.SourcePartyId.ShouldBeNull();
    }
}
