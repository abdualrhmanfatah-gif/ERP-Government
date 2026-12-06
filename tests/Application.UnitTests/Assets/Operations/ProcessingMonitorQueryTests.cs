using ERP_Government.Application.Assets.Operations.Common;
using ERP_Government.Application.Assets.Operations.Queries.GetProcessingStatus;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Common;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets.Operations;

/// <summary>
/// FR-014b, FR-014c, FR-014d, FR-014h: the processing monitor defaults to failed-only,
/// orders by the oldest failed attempt first so the queue cannot starve, clamps paging,
/// and composes its type/stage/effect filters over the derived indicator.
/// </summary>
[TestFixture]
public class ProcessingMonitorQueryTests
{
    private static readonly DateTimeOffset Older = new(2026, 3, 1, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Newer = new(2026, 3, 1, 9, 0, 0, TimeSpan.Zero);

    private AssetOperationTestData _data = null!;
    private AssetOperationPostingMessage _posting = null!;

    [SetUp]
    public void SetUp()
    {
        _data = new AssetOperationTestData();
        _posting = new AssetOperationPostingMessage(_data.Context);
    }

    [TearDown]
    public void TearDown() => _data.Dispose();

    [Test]
    public async Task Default_lists_only_operations_that_need_intervention()
    {
        var failedRequest = ExecutedOperation(AssetOperationType.Registration);
        FailRequest(failedRequest, Older);

        var outstanding = ExecutedOperation(AssetOperationType.Registration);
        _data.PostingRequest(outstanding, OutboxMessageStatus.Pending);

        var completed = ExecutedOperation(AssetOperationType.Registration);
        Complete(completed);

        var idle = ExecutedOperation(AssetOperationType.Registration);

        var page = await MonitorAsync();

        page.Items.ShouldHaveSingleItem().AssetOperationId.ShouldBe(failedRequest.Id);
        page.Items.ShouldNotContain(i => i.AssetOperationId == outstanding.Id);
        page.Items.ShouldNotContain(i => i.AssetOperationId == completed.Id);
        page.Items.ShouldNotContain(i => i.AssetOperationId == idle.Id);
    }

    [Test]
    public async Task A_failed_confirmation_is_listed_even_when_the_request_processed()
    {
        var operation = ExecutedOperation(AssetOperationType.Registration);
        _data.PostingRequest(operation, OutboxMessageStatus.Processed);
        var journal = _data.LedgerEntry(operation, AssetJournalEntryType.Recognition);
        _data.Confirmation(operation, journal, OutboxMessageStatus.Failed, rawError: "deadlock");

        var page = await MonitorAsync();

        var item = page.Items.ShouldHaveSingleItem();
        item.AssetOperationId.ShouldBe(operation.Id);
        item.Processing.State.ShouldBe(AssetProcessingState.NeedsIntervention);
        item.Processing.Stages
            .Single(s => s.Stage == AssetProcessingStage.JournalConfirmation)
            .State.ShouldBe(AssetProcessingState.NeedsIntervention);
    }

    [Test]
    public async Task Ordering_puts_the_oldest_failed_attempt_first()
    {
        var later = ExecutedOperation(AssetOperationType.Registration);
        FailRequest(later, Newer);

        var earlier = ExecutedOperation(AssetOperationType.Registration);
        FailRequest(earlier, Older);

        var page = await MonitorAsync();

        page.Items.Select(i => i.AssetOperationId).ShouldBe([earlier.Id, later.Id]);
    }

    [Test]
    public async Task FailedOnly_false_includes_outstanding_but_not_completed_or_idle()
    {
        var failed = ExecutedOperation(AssetOperationType.Registration);
        FailRequest(failed, Older);

        var pending = ExecutedOperation(AssetOperationType.Registration);
        _data.PostingRequest(pending, OutboxMessageStatus.Pending);

        var completed = ExecutedOperation(AssetOperationType.Registration);
        Complete(completed);

        var idle = ExecutedOperation(AssetOperationType.Registration);

        var page = await MonitorAsync(new GetProcessingStatusQuery(FailedOnly: false));

        page.Items.Select(i => i.AssetOperationId).ShouldBe([failed.Id, pending.Id]);
        page.Items.ShouldNotContain(i => i.AssetOperationId == completed.Id);
        page.Items.ShouldNotContain(i => i.AssetOperationId == idle.Id);
    }

    [Test]
    public async Task Paging_clamps_the_page_and_page_size()
    {
        for (var index = 0; index < 3; index++)
        {
            var operation = ExecutedOperation(AssetOperationType.Registration);
            FailRequest(operation, Older.AddMinutes(index));
        }

        var page = await MonitorAsync(new GetProcessingStatusQuery(Page: 0, PageSize: 500));

        page.Page.ShouldBe(1);
        page.PageSize.ShouldBe(100);
        page.TotalCount.ShouldBe(3);
        page.Items.Count.ShouldBe(3);
        page.HasNextPage.ShouldBeFalse();
    }

    [Test]
    public async Task Paging_walks_the_stable_oldest_first_sequence()
    {
        var first = ExecutedOperation(AssetOperationType.Registration);
        FailRequest(first, Older);

        var second = ExecutedOperation(AssetOperationType.Registration);
        FailRequest(second, Older.AddMinutes(1));

        var page = await MonitorAsync(new GetProcessingStatusQuery(Page: 2, PageSize: 1));

        page.Page.ShouldBe(2);
        page.PageSize.ShouldBe(1);
        page.TotalCount.ShouldBe(2);
        page.Items.ShouldHaveSingleItem().AssetOperationId.ShouldBe(second.Id);
        page.HasPreviousPage.ShouldBeTrue();
        page.HasNextPage.ShouldBeFalse();
    }

    [Test]
    public async Task Type_filter_keeps_only_the_named_type()
    {
        var registration = ExecutedOperation(AssetOperationType.Registration);
        FailRequest(registration, Older);

        var disposal = ExecutedOperation(AssetOperationType.Disposal);
        FailRequest(disposal, Older.AddMinutes(1), effect: (int)AssetJournalEntryType.Disposal);

        var page = await MonitorAsync(new GetProcessingStatusQuery(Type: AssetOperationType.Disposal));

        page.Items.ShouldHaveSingleItem().AssetOperationId.ShouldBe(disposal.Id);
    }

    [Test]
    public async Task Stage_filter_keeps_rows_that_reached_the_named_stage()
    {
        // A receipt has no ledger effect, so its indicator has only the request stage.
        var receipt = ExecutedOperation(AssetOperationType.Receipt);
        FailRequest(receipt, Older);

        var registration = ExecutedOperation(AssetOperationType.Registration);
        _data.PostingRequest(registration, OutboxMessageStatus.Processed);
        var journal = _data.LedgerEntry(registration, AssetJournalEntryType.Recognition);
        _data.Confirmation(registration, journal, OutboxMessageStatus.Failed, rawError: "timeout");

        var page = await MonitorAsync(
            new GetProcessingStatusQuery(Stage: AssetProcessingStage.JournalConfirmation));

        page.Items.ShouldHaveSingleItem().AssetOperationId.ShouldBe(registration.Id);
        page.Items.ShouldNotContain(i => i.AssetOperationId == receipt.Id);
    }

    [Test]
    public async Task Effect_filter_keeps_rows_for_that_financial_effect()
    {
        var receipt = ExecutedOperation(AssetOperationType.Receipt);
        FailRequest(receipt, Older);

        var disposal = ExecutedOperation(AssetOperationType.Disposal);
        FailRequest(disposal, Older.AddMinutes(1), effect: (int)AssetJournalEntryType.Disposal);

        var disposalPage = await MonitorAsync(
            new GetProcessingStatusQuery(Effect: AssetProcessingEffect.Disposal));

        disposalPage.Items.ShouldHaveSingleItem().AssetOperationId.ShouldBe(disposal.Id);

        var recognitionPage = await MonitorAsync(
            new GetProcessingStatusQuery(Effect: AssetProcessingEffect.Recognition));

        recognitionPage.Items.ShouldHaveSingleItem().AssetOperationId.ShouldBe(receipt.Id);
    }

    [Test]
    public async Task Date_filter_uses_the_operation_date()
    {
        var inRange = ExecutedOperation(AssetOperationType.Registration);
        FailRequest(inRange, Older);

        var outOfRange = ExecutedOperation(AssetOperationType.Registration);
        outOfRange.OperationDate = new DateOnly(2026, 4, 1);
        _data.Context.SaveChanges();
        FailRequest(outOfRange, Older.AddMinutes(1));

        var page = await MonitorAsync(
            new GetProcessingStatusQuery(
                FromDate: new DateOnly(2026, 3, 1),
                ToDate: new DateOnly(2026, 3, 31)));

        page.Items.ShouldHaveSingleItem().AssetOperationId.ShouldBe(inRange.Id);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private Task<ERP_Government.Application.Common.Models.PaginatedList<ProcessingStatusItem>>
        MonitorAsync(GetProcessingStatusQuery? query = null) =>
        new GetProcessingStatusQueryHandler(_data.Context, _posting)
            .Handle(query ?? new GetProcessingStatusQuery(), CancellationToken.None);

    private AssetOperation ExecutedOperation(AssetOperationType type) =>
        _data.Operation(type, AssetOperationStatus.Approved, executedById: 7);

    private void FailRequest(AssetOperation operation, DateTimeOffset at, int? effect = null)
    {
        var message = _data.PostingRequest(
            operation,
            OutboxMessageStatus.Failed,
            payload: effect is null
                ? null
                : AssetOperationTestData.RequestPayload(operation.Id, effect.Value));
        message.LastAttemptAt = at;
        _data.Context.SaveChanges();
    }

    private void Complete(AssetOperation operation)
    {
        _data.PostingRequest(operation, OutboxMessageStatus.Processed);
        var journal = _data.LedgerEntry(operation, AssetJournalEntryType.Recognition);
        _data.Confirmation(operation, journal, OutboxMessageStatus.Processed);
    }
}
