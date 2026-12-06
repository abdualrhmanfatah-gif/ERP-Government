using ERP_Government.Application.Assets.JournalLinks.Commands.AllocateExistingEntryLine;
using ERP_Government.Application.Assets.Registrations.Commands.ExecuteRegistration;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Accounting.Entities;
using ERP_Government.Domain.Accounting.Enums;
using ERP_Government.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets.Registrations;

/// <summary>
/// FR-093 at execution: a registration bound to an existing entry completes only
/// when every registration line carries at least one recorded allocation, so the
/// completed document always keeps its accounting trace (R10).
/// </summary>
[TestFixture]
public class LinkExistingEntryAllocationTests
{
    private RegistrationFixture _world = null!;
    private ApplicationDbContext _context = null!;

    [SetUp]
    public void SetUp()
    {
        _world = new RegistrationFixture();
        _context = _world.Context;
    }

    [TearDown]
    public void TearDown()
    {
        _world.Dispose();
    }

    [Test]
    public async Task Executing_without_any_allocation_is_refused_and_stays_Approved()
    {
        var operationId = await _world.CreateAsync(
            accountingMode: AccountingMode.LinkExistingEntry);
        await _world.AddLineAsync(operationId, assetId: _world.Asset.Id);
        await _world.ApproveAsync(operationId);

        var result = await _world.ExecuteHandler.Handle(
            new ExecuteRegistrationCommand(operationId),
            CancellationToken.None);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.AllocationFieldsRequired);
        result.Message.ShouldNotBeNull();
        result.Message.ShouldContain("التخصيص إلزامي عند الربط بقيَد قائمة");
        _context.AssetOperations.AsNoTracking()
            .Single(o => o.Id == operationId)
            .Status
            .ShouldBe(AssetOperationStatus.Approved);
    }

    [Test]
    public async Task Executing_with_one_line_of_two_unallocated_lists_the_missing_line_only()
    {
        var operationId = await _world.CreateAsync(
            accountingMode: AccountingMode.LinkExistingEntry);
        await _world.AddLineAsync(operationId, assetId: _world.Asset.Id);
        await _world.AddLineAsync(operationId, assetId: await SecondAssetIdAsync());
        await _world.ApproveAsync(operationId);

        await AllocateLineAsync(operationId, 1, 1000m);

        var result = await _world.ExecuteHandler.Handle(
            new ExecuteRegistrationCommand(operationId),
            CancellationToken.None);

        result.Succeeded.ShouldBeFalse();
        result.Message.ShouldNotBeNull();
        result.Message.ShouldContain("2");
        _context.AssetOperations.AsNoTracking()
            .Single(o => o.Id == operationId)
            .Status
            .ShouldBe(AssetOperationStatus.Approved);
    }

    [Test]
    public async Task Executing_when_every_line_is_allocated_completes_without_posting()
    {
        var operationId = await _world.CreateAsync(
            accountingMode: AccountingMode.LinkExistingEntry);
        await _world.AddLineAsync(operationId, assetId: _world.Asset.Id);
        await _world.AddLineAsync(operationId, assetId: await SecondAssetIdAsync());
        await AllocateLineAsync(operationId, 1, 1000m);
        await AllocateLineAsync(operationId, 2, 1000m);
        await _world.ApproveAsync(operationId);

        var result = await _world.ExecuteHandler.Handle(
            new ExecuteRegistrationCommand(operationId),
            CancellationToken.None);

        result.Succeeded.ShouldBeTrue(result.Message);
        _context.AssetOperations.AsNoTracking()
            .Single(o => o.Id == operationId)
            .Status
            .ShouldBe(AssetOperationStatus.Completed);
    }

    [Test]
    public async Task Allocating_against_a_registration_line_writes_the_exclusively_allocation_shape()
    {
        var operationId = await _world.CreateAsync(
            accountingMode: AccountingMode.LinkExistingEntry);
        await _world.AddLineAsync(operationId, assetId: _world.Asset.Id);

        await AllocateLineAsync(operationId, 1, 1000m);

        var link = _context.AssetOperationJournalEntries.AsNoTracking()
            .Single(l => l.AssetOperationId == operationId);
        link.LinkPurpose.ShouldBe(AssetJournalLinkPurpose.Allocation);
        link.JournalEntryType.ShouldBe(AssetJournalEntryType.Recognition);
        link.AssetRegistrationLineId.ShouldNotBeNull();
        link.AllocationRole.ShouldBe(AssetAllocationRole.AssetGross);
        link.AllocatedBaseAmount.ShouldBe(1000m);
    }

    private async Task<int> SecondAssetIdAsync()
    {
        var card = new Asset
        {
            Code = "AST-000002",
            Name = "طابعة ليزر",
            AssetGroupId = _world.Group.Id,
            Status = AssetAssetStatus.Active,
            IsActive = true
        };
        _context.Assets.Add(card);
        await _context.SaveChangesAsync();
        return card.Id;
    }

    private async Task AllocateLineAsync(
        int assetOperationId, int registrationLineNumber, decimal allocatedAmount)
    {
        var registrationLine = _context.AssetRegistrationLines.AsNoTracking()
            .Single(l => l.AssetOperationId == assetOperationId
                && l.LineNumber == registrationLineNumber);

        // The posted journal line the registration draws against: exactly one
        // debit leg, and a posting snapshot that freezes the line's base amount
        // so headroom (FR-096) has something to spend.
        var journalEntry = new JournalEntry
        {
            EntryNumber = $"JE-{assetOperationId:D6}-{registrationLineNumber}",
            DocumentDate = RegistrationFixture.OperationDate,
            EntryStatus = EntryStatus.Posted,
            FiscalYearId = 1,
            PeriodId = _context.FiscalPeriods.First().Id
        };
        var journalLine = new JournalEntryLine
        {
            Sequence = 1,
            AccountId = _world.Group.AssetAccountId!.Value,
            CurrencyId = _world.BaseCurrencyId,
            ExchangeRate = 1m,
            Debit = allocatedAmount
        };
        journalEntry.Lines.Add(journalLine);
        _context.JournalEntries.Add(journalEntry);
        await _context.SaveChangesAsync();

        journalEntry.PostingSnapshot = new PostingSnapshot
        {
            BaseCurrencyId = _world.BaseCurrencyId,
            EffectiveDate = RegistrationFixture.OperationDate,
            Lines =
            [
                new PostingSnapshotLine
                {
                    JournalEntryLineId = journalLine.Id,
                    CurrencyId = _world.BaseCurrencyId,
                    OriginalAmount = allocatedAmount,
                    BaseCurrencyId = _world.BaseCurrencyId,
                    ExchangeRate = 1m,
                    ExchangeRateDate = RegistrationFixture.OperationDate,
                    BaseAmount = allocatedAmount
                }
            ]
        };
        await _context.SaveChangesAsync();

        var handler = new AllocateExistingEntryLineCommandHandler(_context);
        var result = await handler.Handle(
            new AllocateExistingEntryLineCommand(
                journalLine.Id,
                registrationLine.Id,
                AssetAllocationRole.AssetGross,
                allocatedAmount),
            CancellationToken.None);

        result.Succeeded.ShouldBeTrue(result.Message);
    }
}

