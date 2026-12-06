using ERP_Government.Application.Assets.JournalLinks.Common;
using ERP_Government.Application.Assets.JournalLinks.Queries.GetOperationJournalLinks;
using ERP_Government.Application.Assets.Operations.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets.JournalLinks;

/// <summary>
/// FR-091, FR-092, FR-093: the journal-link detail is readable only for an operation
/// whose own <c>{Type}.View</c> the caller holds — a shared caller cannot read another
/// type's entries — and it reports a shared entry and the allocation total.
/// </summary>
[TestFixture]
public class JournalLinkAuthorizationTests
{
    private const int CallerId = 7;

    private AssetOperationTestData _data = null!;

    [SetUp]
    public void SetUp() => _data = new AssetOperationTestData();

    [TearDown]
    public void TearDown() => _data.Dispose();

    [Test]
    public async Task Links_are_refused_without_the_operations_own_view_permission()
    {
        var operation = _data.Operation(AssetOperationType.Registration);
        _data.Deny(PermissionCodes.AssetRegistrationsView);

        var result = await LinksAsync(operation.Id);

        result.Succeeded.ShouldBeFalse();
        result.Category.ShouldBe(ErrorCategory.Authorization);
    }

    [Test]
    public async Task Links_are_refused_when_the_caller_only_holds_another_types_view()
    {
        var registration = new AssetOperationTestData(PermissionCodes.AssetReceiptsView);
        var operation = registration.Operation(AssetOperationType.Registration);

        var result = await new GetOperationJournalLinksQueryHandler(
                registration.Context,
                registration.Identity.Object,
                AssetOperationTestData.User(CallerId))
            .Handle(new GetOperationJournalLinksQuery(operation.Id), CancellationToken.None);

        result.Succeeded.ShouldBeFalse();
        result.Category.ShouldBe(ErrorCategory.Authorization);

        registration.Dispose();
    }

    [Test]
    public async Task Links_are_returned_when_the_type_is_readable()
    {
        var operation = _data.Operation(AssetOperationType.Registration);
        var journal = _data.LedgerEntry(operation, AssetJournalEntryType.Recognition);
        _data.Link(operation, journal, AssetJournalEntryType.Recognition);

        var result = await LinksAsync(operation.Id);

        result.Succeeded.ShouldBeTrue();
        var link = result.Value!.Links.ShouldHaveSingleItem();
        link.AssetOperationId.ShouldBe(operation.Id);
        link.JournalEntryId.ShouldBe(journal.Id);
        link.EntryNumber.ShouldBe(journal.EntryNumber);
        link.LinkPurpose.ShouldBe(AssetJournalLinkPurpose.ProducedEntry);
        link.JournalEntryType.ShouldBe(AssetJournalEntryType.Recognition);
        result.Value.IsLinkedToSharedEntry.ShouldBeFalse();
        result.Value.TotalAllocatedBaseAmount.ShouldBe(0m);
    }

    [Test]
    public async Task Links_report_an_entry_shared_by_more_than_one_operation()
    {
        var first = _data.Operation(AssetOperationType.Registration);
        var second = _data.Operation(AssetOperationType.Registration);
        var journal = _data.LedgerEntry(first, AssetJournalEntryType.Recognition);
        _data.Link(first, journal, AssetJournalEntryType.Recognition);
        _data.Link(second, journal, AssetJournalEntryType.Recognition);

        var result = await LinksAsync(first.Id);

        result.Succeeded.ShouldBeTrue();
        result.Value!.IsLinkedToSharedEntry.ShouldBeTrue();
        result.Value.Links.ShouldHaveSingleItem().OperationCountOnEntry.ShouldBe(2);
    }

    [Test]
    public async Task Links_of_an_unknown_operation_are_not_found()
    {
        var result = await LinksAsync(int.MaxValue);

        result.Succeeded.ShouldBeFalse();
        result.Category.ShouldBe(ErrorCategory.NotFound);
    }

    private Task<ERP_Government.Application.Common.Models.Result<OperationJournalLinksResponse>>
        LinksAsync(int operationId) =>
        new GetOperationJournalLinksQueryHandler(
                _data.Context,
                _data.Identity.Object,
                AssetOperationTestData.User(CallerId))
            .Handle(new GetOperationJournalLinksQuery(operationId), CancellationToken.None);
}
