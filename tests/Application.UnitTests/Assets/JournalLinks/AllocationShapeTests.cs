using ERP_Government.Application.Assets.JournalLinks.Commands.AllocateExistingEntryLine;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.UnitTests.Assets.Registrations;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets.JournalLinks;

/// <summary>
/// FR-092, FR-093: the table holds exactly two shapes. A produced link carries no
/// allocation detail at all; an allocation carries all four fields, and the operation
/// it lands on is the registration line's own — never one the caller picked.
/// </summary>
[TestFixture]
public class AllocationShapeTests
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
    public void ProducedLink_HasNoAllocationDetail()
    {
        var link = new AssetOperationJournalEntry
        {
            AssetOperationId = 1,
            JournalEntryId = 2,
            LinkPurpose = AssetJournalLinkPurpose.ProducedEntry,
            JournalEntryType = AssetJournalEntryType.Recognition
        };

        link.LinkPurpose.ShouldBe(AssetJournalLinkPurpose.ProducedEntry);
        link.JournalEntryLineId.ShouldBeNull();
        link.AssetRegistrationLineId.ShouldBeNull();
        link.AllocationRole.ShouldBeNull();
        link.AllocatedBaseAmount.ShouldBeNull();
    }

    [Test]
    public async Task Allocate_WritesAllFourFieldsAndBindsTheRegistrationsOperation()
    {
        var (operationId, registrationLineId) = await RegistrationLineAsync();
        var journalLine = await JournalLinkSeed.PostedLineAsync(
            _fixture.Context,
            accountId: _fixture.Group.AssetAccountId!.Value,
            debit: 1000m,
            credit: 0m,
            availableBaseAmount: 1000m);

        var result = await _handler.Handle(
            new AllocateExistingEntryLineCommand(
                journalLine.Id, registrationLineId, AssetAllocationRole.AssetGross, 1000m),
            CancellationToken.None);

        result.Succeeded.ShouldBeTrue(result.Message);

        var link = _fixture.Context.AssetOperationJournalEntries.Single(l => l.Id == result.Value);
        link.LinkPurpose.ShouldBe(AssetJournalLinkPurpose.Allocation);
        link.JournalEntryLineId.ShouldBe(journalLine.Id);
        link.AssetRegistrationLineId.ShouldBe(registrationLineId);
        link.AllocationRole.ShouldBe(AssetAllocationRole.AssetGross);
        link.AllocatedBaseAmount.ShouldBe(1000m);

        // FR-093: the row belongs to the registration line's operation.
        link.AssetOperationId.ShouldBe(operationId);
        link.JournalEntryId.ShouldBe(journalLine.JournalEntryId);
        link.JournalEntryType.ShouldBe(AssetJournalEntryType.Recognition);
    }

    [Test]
    public async Task Allocate_WithUnknownJournalLine_Fails()
    {
        var (_, registrationLineId) = await RegistrationLineAsync();

        var result = await _handler.Handle(
            new AllocateExistingEntryLineCommand(
                999_999L, registrationLineId, AssetAllocationRole.AssetGross, 100m),
            CancellationToken.None);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.AllocationFieldsRequired);
        result.Category.ShouldBe(ErrorCategory.NotFound);
    }

    [Test]
    public async Task Allocate_WithUnknownRegistrationLine_Fails()
    {
        var journalLine = await JournalLinkSeed.PostedLineAsync(
            _fixture.Context,
            accountId: _fixture.Group.AssetAccountId!.Value,
            debit: 1000m,
            credit: 0m,
            availableBaseAmount: 1000m);

        var result = await _handler.Handle(
            new AllocateExistingEntryLineCommand(
                journalLine.Id, 999_999, AssetAllocationRole.AssetGross, 100m),
            CancellationToken.None);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.AllocationFieldsRequired);
        result.Category.ShouldBe(ErrorCategory.NotFound);
    }

    [TestCase(0L)]
    [TestCase(-5L)]
    public async Task Allocate_WithoutAJournalLineReference_Fails(long journalEntryLineId)
    {
        var (_, registrationLineId) = await RegistrationLineAsync();

        var result = await _handler.Handle(
            new AllocateExistingEntryLineCommand(
                journalEntryLineId, registrationLineId, AssetAllocationRole.AssetGross, 100m),
            CancellationToken.None);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.AllocationFieldsRequired);
        result.Category.ShouldBe(ErrorCategory.Validation);
    }

    [Test]
    public async Task Allocate_WithANonPositiveAmount_Fails()
    {
        var (_, registrationLineId) = await RegistrationLineAsync();
        var journalLine = await JournalLinkSeed.PostedLineAsync(
            _fixture.Context,
            accountId: _fixture.Group.AssetAccountId!.Value,
            debit: 1000m,
            credit: 0m,
            availableBaseAmount: 1000m);

        var result = await _handler.Handle(
            new AllocateExistingEntryLineCommand(
                journalLine.Id, registrationLineId, AssetAllocationRole.AssetGross, 0m),
            CancellationToken.None);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.AllocationFieldsRequired);
        result.Category.ShouldBe(ErrorCategory.Validation);
    }

    [Test]
    public async Task Allocate_WithARoleOutsideTheEnum_Fails()
    {
        var (_, registrationLineId) = await RegistrationLineAsync();
        var journalLine = await JournalLinkSeed.PostedLineAsync(
            _fixture.Context,
            accountId: _fixture.Group.AssetAccountId!.Value,
            debit: 1000m,
            credit: 0m,
            availableBaseAmount: 1000m);

        var result = await _handler.Handle(
            new AllocateExistingEntryLineCommand(
                journalLine.Id, registrationLineId, (AssetAllocationRole)99, 100m),
            CancellationToken.None);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.AllocationRoleMismatch);
    }

    private async Task<(int OperationId, int RegistrationLineId)> RegistrationLineAsync()
    {
        var operationId = await _fixture.CreateAsync();
        var lineId = await _fixture.AddLineAsync(operationId, assetId: _fixture.Asset.Id);
        return (operationId, lineId);
    }
}

