using ERP_Government.Application.Assets.Registrations.Commands.AddRegistrationLine;
using ERP_Government.Application.Assets.Registrations.Commands.ExecuteRegistration;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Assets.Registrations.Common;
using ERP_Government.Application.Common.Models;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets.Registrations;

/// <summary>
/// FR-039a…FR-039d: a registration may cite a count line only while that count is
/// completed and its review documented — checked when the line is linked and again when
/// the document executes — and one unregistered-found count line yields at most one
/// registration, whoever asks first.
/// </summary>
[TestFixture]
public class CountSourceGuardTests
{
    private RegistrationFixture _fixture = null!;

    [SetUp]
    public void SetUp() => _fixture = new RegistrationFixture();

    [TearDown]
    public void TearDown() => _fixture.Dispose();

    [Test]
    public async Task AddLine_WhenCountIsNotCompleted_Fails()
    {
        var (_, _, unregistered, _) = await _fixture.SeedCountAsync(completed: false, reviewed: false);
        var operationId = await _fixture.CreateAsync(AssetRegistrationSource.Count);

        var result = await TryAddLineAsync(operationId, unregistered.Id);

        result.Code.ShouldBe(ErrorCodes.Assets.CountSourceNotCompleted);
    }

    [Test]
    public async Task AddLine_WhenCountIsCompletedButNotReviewed_Fails()
    {
        var (_, _, unregistered, _) = await _fixture.SeedCountAsync(completed: true, reviewed: false);
        var operationId = await _fixture.CreateAsync(AssetRegistrationSource.Count);

        var result = await TryAddLineAsync(operationId, unregistered.Id);

        result.Code.ShouldBe(ErrorCodes.Assets.CountSourceNotReviewed);
    }

    [Test]
    public async Task AddLine_WhenCountIsCancelled_Fails()
    {
        var (countOperation, _, unregistered, _) = await _fixture.SeedCountAsync();
        countOperation.Status = AssetOperationStatus.Cancelled;
        await _fixture.Context.SaveChangesAsync(CancellationToken.None);

        var operationId = await _fixture.CreateAsync(AssetRegistrationSource.Count);
        var result = await TryAddLineAsync(operationId, unregistered.Id);

        result.Code.ShouldBe(ErrorCodes.Assets.CountSourceInvalid);
    }

    [Test]
    public async Task AddLine_ForUnregisteredFoundItem_CreatesTheAssetCard()
    {
        var (_, _, unregistered, _) = await _fixture.SeedCountAsync();
        var operationId = await _fixture.CreateAsync(AssetRegistrationSource.Count);

        var lineId = await _fixture.AddLineAsync(
            operationId,
            sourceCountLineId: unregistered.Id,
            assetGroupId: _fixture.Group.Id);

        var line = await _fixture.Context.AssetRegistrationLines.SingleAsync(l => l.Id == lineId);
        line.AssetId.ShouldNotBe(_fixture.Asset.Id);

        var card = await _fixture.Context.Assets.SingleAsync(a => a.Id == line.AssetId);
        card.Name.ShouldBe(unregistered.UnregisteredDescription);
        card.AssetGroupId.ShouldBe(_fixture.Group.Id);
        card.LocationId.ShouldBe(_fixture.PhysicalLocation.Id);
        // Asset-card lifecycle decision: every new card starts Draft — recognition,
        // not the settlement of a count line, is what completes it to Active.
        card.Status.ShouldBe(AssetAssetStatus.Draft);

        // The settled line names the card it created, so a cancelled registration
        // can re-link the same card later (reuse, never re-create).
        var countLine = await _fixture.Context.AssetCountLines
            .SingleAsync(l => l.Id == unregistered.Id);
        countLine.AssetId.ShouldBe(line.AssetId);
    }

    [Test]
    public async Task AddLine_ForUnregisteredFoundItemWithoutGroup_Fails()
    {
        var (_, _, unregistered, _) = await _fixture.SeedCountAsync();
        var operationId = await _fixture.CreateAsync(AssetRegistrationSource.Count);

        var result = await TryAddLineAsync(operationId, unregistered.Id, assetGroupId: null);

        result.Code.ShouldBe(ErrorCodes.Assets.AssetGroupNotFound);
    }

    [Test]
    public async Task AddLine_WhenCountLineIsClaimedByAnotherRegistration_Fails()
    {
        var (_, _, unregistered, _) = await _fixture.SeedCountAsync();
        await SeedClaimAsync(unregistered);

        var operationId = await _fixture.CreateAsync(AssetRegistrationSource.Count);
        var result = await TryAddLineAsync(operationId, unregistered.Id, assetGroupId: _fixture.Group.Id);

        result.Code.ShouldBe(ErrorCodes.Assets.CountLineAlreadyRegistered);
        result.Category.ShouldBe(ErrorCategory.Conflict);
    }

    [Test]
    public async Task Execute_ReChecksTheCountSource_AndRejectsACancelledCount()
    {
        var (countOperation, _, unregistered, _) = await _fixture.SeedCountAsync();
        var operationId = await _fixture.CreateAsync(AssetRegistrationSource.Count);
        await _fixture.AddLineAsync(
            operationId, sourceCountLineId: unregistered.Id, assetGroupId: _fixture.Group.Id);
        await _fixture.ApproveAsync(operationId);

        countOperation.Status = AssetOperationStatus.Cancelled;
        await _fixture.Context.SaveChangesAsync(CancellationToken.None);

        var result = await _fixture.ExecuteHandler.Handle(
            new ExecuteRegistrationCommand(operationId), CancellationToken.None);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.CountSourceInvalid);
    }

    [Test]
    public async Task Execute_WhenTheCardIsAlreadyRecognizedByAnotherRegistration_Fails()
    {
        var (_, _, unregistered, _) = await _fixture.SeedCountAsync();
        var operationId = await _fixture.CreateAsync(AssetRegistrationSource.Count);
        var lineId = await _fixture.AddLineAsync(
            operationId, sourceCountLineId: unregistered.Id, assetGroupId: _fixture.Group.Id);
        await _fixture.ApproveAsync(operationId);

        // The card this document created is already recognized by a completed
        // registration elsewhere; with the card persisted on the count line, the
        // duplicate-recognition check — not the claim pointer — is what refuses the
        // second recognition at execution.
        var line = await _fixture.Context.AssetRegistrationLines.SingleAsync(l => l.Id == lineId);
        var other = new AssetOperation
        {
            OperationNumber = "ASOP-C2",
            OperationType = AssetOperationType.Registration,
            OperationDate = RegistrationFixture.OperationDate,
            Status = AssetOperationStatus.Completed
        };
        _fixture.Context.AssetOperations.Add(other);
        _fixture.Context.AssetRegistrationLines.Add(new AssetRegistrationLine
        {
            AssetOperationId = other.Id,
            LineNumber = 1,
            AssetId = line.AssetId,
            SourceCountLineId = unregistered.Id,
            CurrencyId = _fixture.BaseCurrencyId,
            BaseCurrencyId = _fixture.BaseCurrencyId,
            PurchaseCost = 1000m,
            RecognizedCost = 1000m
        });
        await _fixture.Context.SaveChangesAsync(CancellationToken.None);

        var result = await _fixture.ExecuteHandler.Handle(
            new ExecuteRegistrationCommand(operationId), CancellationToken.None);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.RecognitionAlreadyExists);
    }

    private async Task<Result<int>> TryAddLineAsync(
        int assetOperationId,
        int sourceCountLineId,
        int? assetGroupId = null) =>
        await _fixture.AddLineHandler.Handle(
            new AddRegistrationLineCommand(
                assetOperationId,
                AssetId: null,
                SourceAssetReceiptLineId: null,
                sourceCountLineId,
                assetGroupId,
                AssetAcquisitionType.Purchase,
                RegistrationFixture.OperationDate,
                SourcePartyId: null,
                DocumentNumber: null,
                _fixture.BaseCurrencyId,
                1000m,
                0m,
                MeasurementAmount: null,
                ExchangeRate: null,
                ExchangeRateDate: null,
                0m,
                0m,
                ResidualValueBaseAmount: null,
                AvailableForUseDate: null,
                Notes: null),
            CancellationToken.None);

    /// <summary>
    /// Claims the line for another registration through the same atomic helper the
    /// link step uses, then writes that operation's registration line citing it.
    /// </summary>
    private async Task SeedClaimAsync(AssetCountLine countLine)
    {
        var other = new AssetOperation
        {
            OperationNumber = "ASOP-C2",
            OperationType = AssetOperationType.Registration,
            OperationDate = RegistrationFixture.OperationDate,
            Status = AssetOperationStatus.Draft
        };
        _fixture.Context.AssetOperations.Add(other);
        _fixture.Context.AssetRegistrations.Add(new AssetRegistration
        {
            AssetOperation = other,
            SourceType = AssetRegistrationSource.Count,
            AccountingMode = AccountingMode.CreateEntry,
            CounterAccountId = _fixture.CounterAccount.Id
        });
        await _fixture.Context.SaveChangesAsync(CancellationToken.None);

        // The link step's claim would already have refused this; the pointer is
        // forced here to represent a competing claim that slipped past it, which is
        // exactly the state the execution-time re-check exists to catch (R09).
        countLine.AssetRegistrationOperationId = other.Id;
        await _fixture.Context.SaveChangesAsync(CancellationToken.None);

        _fixture.Context.AssetRegistrationLines.Add(new AssetRegistrationLine
        {
            AssetOperationId = other.Id,
            LineNumber = 1,
            AssetId = _fixture.Asset.Id,
            SourceCountLineId = countLine.Id,
            CurrencyId = _fixture.BaseCurrencyId,
            BaseCurrencyId = _fixture.BaseCurrencyId,
            PurchaseCost = 1000m
        });
        await _fixture.Context.SaveChangesAsync(CancellationToken.None);
    }
}
