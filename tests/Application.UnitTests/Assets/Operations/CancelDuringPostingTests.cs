using ERP_Government.Application.Assets.Operations.Commands.CancelOperation;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Models;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Common;
using ERP_Government.Domain.Security.Entities;
using ERP_Government.Domain.Security.Enums;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets.Operations;

/// <summary>
/// FR-013c: cancelling an operation that has already started posting to the ledger.
/// The discriminator is the outbox itself — any posting request in any state — plus a
/// recorded executor, so no extra document status or column is introduced.
/// </summary>
[TestFixture]
public class CancelDuringPostingTests
{
    private const int ApproverId = 20;

    private AssetOperationTestData _data = null!;

    [SetUp]
    public void SetUp() => _data = new AssetOperationTestData();

    [TearDown]
    public void TearDown() => _data.Dispose();

    [Test]
    public async Task Cancel_AnApprovedOperation_WithNoPostingMessage_Succeeds()
    {
        var operation = _data.Operation(
            type: AssetOperationType.Registration, status: AssetOperationStatus.Approved);

        var result = await CancelAsync(operation, "قبل بدء الترحيل");

        result.Succeeded.ShouldBeTrue();
        StatusOf(operation).ShouldBe(AssetOperationStatus.Cancelled);
        _data.Table<ApprovalHistory>().ShouldHaveSingleItem()
            .Action.ShouldBe(ApprovalAction.Cancel);
    }

    [TestCase(OutboxMessageStatus.Pending, TestName = "Cancel_WhileQueued_IsRefused")]
    [TestCase(OutboxMessageStatus.Processing, TestName = "Cancel_WhileInFlight_IsRefused")]
    [TestCase(OutboxMessageStatus.Failed, TestName = "Cancel_WhileRetrying_IsRefused")]
    [TestCase(OutboxMessageStatus.Processed, TestName = "Cancel_AfterProcessingStarted_IsRefused")]
    public async Task Cancel_IsRefused_WhenAPostingMessageExistsInAnyState(OutboxMessageStatus status)
    {
        var operation = _data.Operation(
            type: AssetOperationType.Registration, status: AssetOperationStatus.Approved);
        var message = _data.PostingRequest(operation, status);

        var result = await CancelAsync(operation, "أثناء الترحيل");

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.OperationPostingInProgress);
        result.Category.ShouldBe(ErrorCategory.BusinessRule);

        StatusOf(operation).ShouldBe(AssetOperationStatus.Approved);
        _data.Table<ApprovalHistory>().ShouldBeEmpty();

        // The message the guard read is left exactly as it was: a refusal is not an
        // intervention in the outbox (FR-014).
        _data.Table<OutboxMessage>().ShouldHaveSingleItem().Id.ShouldBe(message.Id);
        _data.Table<OutboxMessage>().ShouldHaveSingleItem().Status.ShouldBe(status);
    }

    [Test]
    public async Task Cancel_IsRefused_WhenTheExecutorIsAlreadyRecorded()
    {
        var operation = _data.Operation(
            type: AssetOperationType.Registration,
            status: AssetOperationStatus.Approved,
            executedById: ApproverId);

        var result = await CancelAsync(operation, "بعد التنفيذ");

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.OperationPostingInProgress);
        result.Category.ShouldBe(ErrorCategory.BusinessRule);
        StatusOf(operation).ShouldBe(AssetOperationStatus.Approved);
        _data.Table<ApprovalHistory>().ShouldBeEmpty();
    }

    [Test]
    public async Task Cancel_IsRefused_WhenTheExecutionTimeIsRecordedWithoutAnExecutor()
    {
        // ExecutedAt alone is enough: the rule reads "a execution was recorded", never
        // "an executor happened to be known".
        var operation = _data.Operation(
            type: AssetOperationType.Registration, status: AssetOperationStatus.Approved);
        operation.ExecutedAt = DateTimeOffset.UtcNow;
        _data.Context.SaveChanges();

        var result = await CancelAsync(operation, "بعد التنفيذ");

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.OperationPostingInProgress);
        StatusOf(operation).ShouldBe(AssetOperationStatus.Approved);
    }

    [Test]
    public async Task Cancel_FromAnActiveStatusThatHasNotStartedPosting_IgnoresTheOutboxGuard()
    {
        // The guard is specific to the Approved edge: an operation that never reached
        // approval has no posting to interrupt, so its cancellation stays a plain
        // status change (FR-013).
        var operation = _data.Operation(type: AssetOperationType.Registration);

        var result = await CancelAsync(operation, "قبل الاعتماد");

        result.Succeeded.ShouldBeTrue();
        StatusOf(operation).ShouldBe(AssetOperationStatus.Cancelled);
    }

    // ── Helpers ─────────────────────────────────────────────────────────────

    private Task<Result> CancelAsync(AssetOperation operation, string reason) =>
        new CancelOperationCommandHandler(
            _data.Context, _data.Identity.Object, AssetOperationTestData.User(ApproverId))
            .Handle(
                new CancelOperationCommand(
                    operation.Id, (byte[])operation.RowVersion.Clone(), reason),
                CancellationToken.None);

    private AssetOperationStatus StatusOf(AssetOperation operation) =>
        _data.Context.AssetOperations.AsNoTracking()
            .Single(o => o.Id == operation.Id)
            .Status;
}
