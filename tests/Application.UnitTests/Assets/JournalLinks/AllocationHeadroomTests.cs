using ERP_Government.Application.Assets.JournalLinks.Commands.AllocateExistingEntryLine;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.UnitTests.Assets.Registrations;
using ERP_Government.Domain.Accounting.Entities;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets.JournalLinks;

/// <summary>
/// FR-094, FR-095, FR-096: what may be taken from a journal line. The ceiling is that
/// line's frozen base amount, the account and the debit/credit side must be the ones
/// the role names, and nothing is ever compared across currencies.
/// </summary>
[TestFixture]
public class AllocationHeadroomTests
{
    private RegistrationFixture _fixture = null!;
    private AllocateExistingEntryLineCommandHandler _handler = null!;

    [SetUp]
    public void SetUp()
    {
        _fixture = new RegistrationFixture();
        _handler = new AllocateExistingEntryLineCommandHandler(_fixture.Context);
    }

    [TearDown]
    public void TearDown() => _fixture.Dispose();

    [Test]
    public async Task Allocate_WithinTheLinesBaseAmount_Succeeds()
    {
        var (_, registrationLineId) = await RegistrationLineAsync();
        var journalLine = await AssetGrossLineAsync(availableBaseAmount: 1000m);

        var result = await AllocateAsync(journalLine.Id, registrationLineId, 1000m);

        result.Succeeded.ShouldBeTrue(result.Message);
        (await AllocatedTotalAsync(journalLine.Id)).ShouldBe(1000m);
    }

    [Test]
    public async Task Allocate_PastTheLinesBaseAmount_FailsAndWritesNothing()
    {
        var (_, registrationLineId) = await RegistrationLineAsync();
        var journalLine = await AssetGrossLineAsync(availableBaseAmount: 1000m);

        var result = await AllocateAsync(journalLine.Id, registrationLineId, 1000.01m);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.AllocationExceedsAvailableAmount);
        (await AllocatedTotalAsync(journalLine.Id)).ShouldBe(0m);
        _fixture.Context.AssetOperationJournalEntries.ShouldNotContain(l => l.JournalEntryLineId == journalLine.Id);
    }

    [Test]
    public async Task Allocate_TakesTheLineDownToItsLastPart_ThenRefusesMore()
    {
        var (_, firstLineId) = await RegistrationLineAsync();
        var (_, secondLineId) = await RegistrationLineAsync(NewAsset("AST-000002"));
        var journalLine = await AssetGrossLineAsync(availableBaseAmount: 1000m);

        (await AllocateAsync(journalLine.Id, firstLineId, 600m)).Succeeded.ShouldBeTrue();
        (await AllocateAsync(journalLine.Id, secondLineId, 400m)).Succeeded.ShouldBeTrue();

        var overflow = await AllocateAsync(journalLine.Id, secondLineId, 0.01m);

        overflow.Succeeded.ShouldBeFalse();
        overflow.Code.ShouldBe(ErrorCodes.Assets.AllocationExceedsAvailableAmount);
        (await AllocatedTotalAsync(journalLine.Id)).ShouldBe(1000m);
    }

    [Test]
    public async Task Allocate_ComparesTheFrozenBaseAmount_NotTheDocumentsAmount()
    {
        // FR-096: the line was written in a foreign currency at a rate; only its base
        // amount counts, so a document amount of 5,000 says nothing about the ceiling.
        var (_, registrationLineId) = await RegistrationLineAsync();
        var journalLine = await JournalLinkSeed.PostedLineAsync(
            _fixture.Context,
            accountId: _fixture.Group.AssetAccountId!.Value,
            debit: 5000m,
            credit: 0m,
            availableBaseAmount: 1000m,
            currencyId: _fixture.ForeignCurrencyId,
            exchangeRate: 5m);

        (await AllocateAsync(journalLine.Id, registrationLineId, 1000m)).Succeeded.ShouldBeTrue();
        (await AllocateAsync(journalLine.Id, registrationLineId, 1m)).Code
            .ShouldBe(ErrorCodes.Assets.AllocationExceedsAvailableAmount);
    }

    [Test]
    public async Task Allocate_OnAnAccountThatIsNotTheRoles_Fails()
    {
        var (_, registrationLineId) = await RegistrationLineAsync();
        var journalLine = await JournalLinkSeed.PostedLineAsync(
            _fixture.Context,
            accountId: _fixture.CounterAccount.Id,
            debit: 1000m,
            credit: 0m,
            availableBaseAmount: 1000m);

        var result = await AllocateAsync(journalLine.Id, registrationLineId, 100m);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.AllocationRoleMismatch);
    }

    [Test]
    public async Task Allocate_WithTheWrongDirectionForTheRole_Fails()
    {
        var (_, registrationLineId) = await RegistrationLineAsync();
        var journalLine = await JournalLinkSeed.PostedLineAsync(
            _fixture.Context,
            accountId: _fixture.Group.AssetAccountId!.Value,
            debit: 0m,
            credit: 1000m,
            availableBaseAmount: 1000m);

        var result = await AllocateAsync(journalLine.Id, registrationLineId, 100m);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.AllocationRoleMismatch);
    }

    [Test]
    public async Task Allocate_AccumulatedDepreciationTakesTheCreditSideOfItsOwnAccount()
    {
        var (_, registrationLineId) = await RegistrationLineAsync();
        var journalLine = await JournalLinkSeed.PostedLineAsync(
            _fixture.Context,
            accountId: _fixture.Group.AccumulatedDepreciationAccountId!.Value,
            debit: 0m,
            credit: 250m,
            availableBaseAmount: 250m);

        var result = await AllocateAsync(
            journalLine.Id, registrationLineId, 250m, AssetAllocationRole.AccumulatedDepreciation);

        result.Succeeded.ShouldBeTrue(result.Message);
    }

    private async Task<Result<int>> AllocateAsync(
        long journalEntryLineId,
        int registrationLineId,
        decimal amount,
        AssetAllocationRole role = AssetAllocationRole.AssetGross) =>
        await _handler.Handle(
            new AllocateExistingEntryLineCommand(
                journalEntryLineId, registrationLineId, role, amount),
            CancellationToken.None);

    private Task<JournalEntryLine> AssetGrossLineAsync(decimal availableBaseAmount) =>
        JournalLinkSeed.PostedLineAsync(
            _fixture.Context,
            accountId: _fixture.Group.AssetAccountId!.Value,
            debit: availableBaseAmount,
            credit: 0m,
            availableBaseAmount: availableBaseAmount);

    private async Task<decimal> AllocatedTotalAsync(long journalEntryLineId) =>
        await _fixture.Context.AssetOperationJournalEntries
            .Where(l => l.JournalEntryLineId == journalEntryLineId)
            .SumAsync(l => (decimal?)(l.AllocatedBaseAmount ?? 0m)) ?? 0m;

    private async Task<(int OperationId, int RegistrationLineId)> RegistrationLineAsync(
        Asset? asset = null)
    {
        var operationId = await _fixture.CreateAsync();
        var lineId = await _fixture.AddLineAsync(operationId, assetId: asset?.Id ?? _fixture.Asset.Id);
        return (operationId, lineId);
    }

    private Asset NewAsset(string code)
    {
        var asset = new Asset
        {
            Code = code,
            Name = $"أصل {code}",
            AssetGroup = _fixture.Group,
            Status = AssetAssetStatus.Active,
            IsActive = true
        };
        _fixture.Context.Assets.Add(asset);
        _fixture.Context.SaveChanges();
        return asset;
    }
}

