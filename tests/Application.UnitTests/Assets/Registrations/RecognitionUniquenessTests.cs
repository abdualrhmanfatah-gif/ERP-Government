using ERP_Government.Application.Assets.Registrations.Commands.AddRegistrationLine;
using ERP_Government.Application.Assets.Registrations.Commands.ExecuteRegistration;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Models;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Events.Assets;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets.Registrations;

/// <summary>
/// FR-040: one asset is recognised once. The rule is evaluated against registrations
/// that have actually executed — a draft or an approved-but-unexecuted document blocks
/// nothing, because two simultaneous documents must not deadlock each other before
/// either has posted.
/// </summary>
[TestFixture]
public class RecognitionUniquenessTests
{
    private RegistrationFixture _fixture = null!;

    [SetUp]
    public void SetUp() => _fixture = new RegistrationFixture();

    [TearDown]
    public void TearDown() => _fixture.Dispose();

    [Test]
    public async Task Execute_WhenAssetWasAlreadyRecognised_Fails()
    {
        var first = await CreateApprovedRegistrationAsync();
        await ExecuteAsync(first);

        var second = await CreateApprovedRegistrationAsync();
        var result = await ExecuteAsync(second);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.RecognitionAlreadyExists);
        result.Category.ShouldBe(ErrorCategory.Conflict);

        var operation = await _fixture.Context.AssetOperations.SingleAsync(o => o.Id == second);
        operation.Status.ShouldBe(AssetOperationStatus.Approved);
        operation.DomainEvents.OfType<AssetOperationPostingRequested>().ShouldBeEmpty();
    }

    [Test]
    public async Task Execute_WhenOtherRegistrationIsDraft_DoesNotBlock()
    {
        await SeedRecognitionAsync(_fixture.Asset, AssetOperationStatus.Draft, executed: false);

        var operationId = await CreateApprovedRegistrationAsync();
        var result = await ExecuteAsync(operationId);

        result.Succeeded.ShouldBeTrue(result.Message);
        RecognisedCostOf(operationId).ShouldBe(1000m);
    }

    [Test]
    public async Task Execute_WhenOtherRegistrationApprovedButNotExecuted_DoesNotBlock()
    {
        await SeedRecognitionAsync(_fixture.Asset, AssetOperationStatus.Approved, executed: false);

        var operationId = await CreateApprovedRegistrationAsync();
        var result = await ExecuteAsync(operationId);

        result.Succeeded.ShouldBeTrue(result.Message);
        RecognisedCostOf(operationId).ShouldBe(1000m);
    }

    [Test]
    public async Task AddLine_WhenAssetIsAlreadyInTheSameDocument_Fails()
    {
        var operationId = await _fixture.CreateAsync();
        await _fixture.AddLineAsync(operationId, assetId: _fixture.Asset.Id);

        var result = await _fixture.AddLineHandler.Handle(
            new AddRegistrationLineCommand(
                operationId,
                _fixture.Asset.Id,
                SourceAssetReceiptLineId: null,
                SourceCountLineId: null,
                AssetGroupId: null,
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

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.RecognitionAlreadyExists);
    }

    [Test]
    public async Task Execute_FreezesRecognizedCostAndRaisesTheRecognitionRequest()
    {
        var operationId = await CreateApprovedRegistrationAsync();
        var result = await ExecuteAsync(operationId);

        result.Succeeded.ShouldBeTrue(result.Message);
        RecognisedCostOf(operationId).ShouldBe(1000m);

        var operation = await _fixture.Context.AssetOperations.SingleAsync(o => o.Id == operationId);
        operation.Status.ShouldBe(AssetOperationStatus.Approved);
        operation.ExecutedById.ShouldNotBeNull();

        var request = operation.DomainEvents.OfType<AssetOperationPostingRequested>().Single();
        request.Effect.ShouldBe(AssetJournalEntryType.Recognition);
        request.Lines.Sum(l => l.Debit).ShouldBe(request.Lines.Sum(l => l.Credit));
        request.Lines.Sum(l => l.Debit).ShouldBe(1000m);
    }

    private async Task<int> CreateApprovedRegistrationAsync()
    {
        var operationId = await _fixture.CreateAsync();
        await _fixture.AddLineAsync(operationId, assetId: _fixture.Asset.Id);
        await _fixture.ApproveAsync(operationId);
        return operationId;
    }

    private Task<Result> ExecuteAsync(int operationId) =>
        _fixture.ExecuteHandler.Handle(
            new ExecuteRegistrationCommand(operationId), CancellationToken.None);

    private decimal RecognisedCostOf(int operationId) =>
        _fixture.Context.AssetRegistrationLines
            .Where(l => l.AssetOperationId == operationId)
            .Select(l => l.RecognizedCost)
            .Single()!.Value;

    /// <summary>Seeds another registration document that already carries this asset.</summary>
    private async Task SeedRecognitionAsync(Asset asset, AssetOperationStatus status, bool executed)
    {
        var operation = new AssetOperation
        {
            OperationNumber = "ASOP-R0001",
            OperationType = AssetOperationType.Registration,
            OperationDate = RegistrationFixture.OperationDate,
            Status = status,
            ExecutedById = executed ? 5 : null,
            ExecutedAt = executed ? DateTimeOffset.UtcNow : null
        };
        _fixture.Context.AssetOperations.Add(operation);

        _fixture.Context.AssetRegistrations.Add(new AssetRegistration
        {
            AssetOperation = operation,
            SourceType = AssetRegistrationSource.Direct,
            AccountingMode = AccountingMode.LinkExistingEntry,
            DocumentNumber = "DOC-R"
        });

        await _fixture.Context.SaveChangesAsync(CancellationToken.None);

        _fixture.Context.AssetRegistrationLines.Add(new AssetRegistrationLine
        {
            AssetOperationId = operation.Id,
            LineNumber = 1,
            AssetId = asset.Id,
            CurrencyId = _fixture.BaseCurrencyId,
            BaseCurrencyId = _fixture.BaseCurrencyId,
            PurchaseCost = 500m
        });
        await _fixture.Context.SaveChangesAsync(CancellationToken.None);
    }
}
