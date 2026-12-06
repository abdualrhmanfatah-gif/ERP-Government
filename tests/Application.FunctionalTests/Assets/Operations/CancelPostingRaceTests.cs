using ERP_Government.Application.Accounting.Integration.Assets;
using ERP_Government.Application.Assets.Operations.Commands.ApproveOperation;
using ERP_Government.Application.Assets.Operations.Commands.CancelOperation;
using ERP_Government.Application.Assets.Operations.Commands.ExecuteOperation;
using ERP_Government.Application.Assets.Operations.Commands.SubmitOperation;
using ERP_Government.Application.Assets.Operations.Common;
using ERP_Government.Application.Assets.Receipts.Commands.AddReceiptLine;
using ERP_Government.Application.Assets.Receipts.Commands.CreateReceipt;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Accounting.Entities;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Common;
using ERP_Government.Domain.Events.Accounting;
using ERP_Government.Domain.Events.Assets;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.FunctionalTests.Assets.Operations;

/// <summary>
/// FR-013c, FR-013d: cancellation racing the posting of the same operation — the
/// outbox decides who wins, a cancelled operation is never given a ledger entry, and
/// <c>Cancelled</c> never becomes <c>Completed</c>.
/// </summary>
[TestFixture]
public class CancelPostingRaceTests : TestBase
{
    private int _locationId;
    private int _employeeId;
    private int _stockTransactionId;

    [SetUp]
    public override async Task SetUp()
    {
        await base.SetUp();

        await AssetTestFixtures.EnsureAssetOperationSequenceAsync();

        _locationId = await AssetTestFixtures.CreateLocationAsync("LOC-CXL-01");
        var unitId = await AssetTestFixtures.CreateUnitAsync("UN-CXL-01");
        var warehouseId = await AssetTestFixtures.CreateWarehouseAsync("WH-CXL-01");
        var itemId = await AssetTestFixtures.CreateItemAsync("ITM-CXL-01", unitId, isStockManaged: true);
        _stockTransactionId = await AssetTestFixtures.CreateAssetDirectedStockTransactionAsync(
            itemId, unitId, warehouseId, _locationId, quantity: 1m);
        _employeeId = await AssetTestFixtures.CreateReceiverAsync("EMP-CXL-01");

        // The preparer signs in last so it is the current user when each test starts;
        // the approver/executor is created inside the arrange helper, once the document
        // is ready to leave the preparer's hands.
        await AssetTestFixtures.RunAsUserWithPermissionsAsync(
            "assets.cancel.preparer@local",
            PermissionCodes.AssetReceiptsPrepare,
            PermissionCodes.AssetReceiptsSubmit);
    }

    [Test]
    public async Task Cancel_ThatPrecededPosting_Wins_AndTheLateExecutionFailsClosed()
    {
        var operationId = await CreateApprovedReceiptAsync();

        // The cancellation commits first: no message, no execution markers, nothing
        // for the ledger to pick up (FR-013c).
        var cancel = await TestApp.SendAsync(new CancelOperationCommand(
            operationId, await RowVersionOfAsync(operationId), "التزمت الخطة قبل التنفيذ"));
        cancel.Succeeded.ShouldBeTrue();

        var execute = await TestApp.SendAsync(new ExecuteOperationCommand(
            operationId, await RowVersionOfAsync(operationId)));
        execute.Succeeded.ShouldBeFalse();
        execute.Code.ShouldBe("Assets.OperationCancelled");

        await AssertNeverReachedTheLedgerAsync(operationId);
    }

    [Test]
    public async Task Cancel_ReadFromTheVersionBeforeExecution_LosesTheRace()
    {
        var operationId = await CreateApprovedReceiptAsync();
        var versionBeforeExecution = await RowVersionOfAsync(operationId);

        var execute = await TestApp.SendAsync(new ExecuteOperationCommand(
            operationId, versionBeforeExecution));
        execute.Succeeded.ShouldBeTrue();

        // The cancellation was decided on the version it read before posting started:
        // exactly one of the two wins, and it is not this one (FR-013c).
        var cancel = await TestApp.SendAsync(new CancelOperationCommand(
            operationId, versionBeforeExecution, "أثناء بدء الترحيل"));
        cancel.Succeeded.ShouldBeFalse();
        cancel.Code.ShouldBe("Request.ConcurrencyConflict");

        await AssertPostingOwnsTheOperationAsync(operationId);
    }

    [Test]
    public async Task Cancel_WhenPostingHasAlreadyStarted_IsRefusedByTheOutboxDiscriminator()
    {
        var operationId = await CreateApprovedReceiptAsync();

        var execute = await TestApp.SendAsync(new ExecuteOperationCommand(
            operationId, await RowVersionOfAsync(operationId)));
        execute.Succeeded.ShouldBeTrue();

        // A fresh token, so the refusal is the outbox discriminator itself and not a
        // concurrency rejection (FR-013c).
        var cancel = await TestApp.SendAsync(new CancelOperationCommand(
            operationId, await RowVersionOfAsync(operationId), "أثناء بدء الترحيل"));
        cancel.Succeeded.ShouldBeFalse();
        cancel.Code.ShouldBe("Assets.OperationPostingInProgress");

        await AssertPostingOwnsTheOperationAsync(operationId);
    }

    [Test]
    public async Task ALatePostingRequest_ForACancelledOperation_WritesNoEntry()
    {
        var operationId = await CreateApprovedReceiptAsync();

        var cancel = await TestApp.SendAsync(new CancelOperationCommand(
            operationId, await RowVersionOfAsync(operationId), "أُلغي قبل الترحيل"));
        cancel.Succeeded.ShouldBeTrue();

        // The request that was already on its way when the cancellation committed
        // (FR-013d): it re-reads the row inside the entry-writing transaction and
        // aborts before any financial write.
        var operation = await OperationOfAsync(operationId);
        var exception = await Should.ThrowAsync<AssetOperationPostingException>(
            () => PublishPostingRequestAsync(operation));

        exception.Code.ShouldBe("Assets.OperationCancelled");

        await AssertNeverReachedTheLedgerAsync(operationId);
    }

    [Test]
    public async Task ALateConfirmation_ForACancelledOperation_NeverCompletesIt()
    {
        var operationId = await CreateApprovedReceiptAsync();

        var cancel = await TestApp.SendAsync(new CancelOperationCommand(
            operationId, await RowVersionOfAsync(operationId), "أُلغي قبل الترحيل"));
        cancel.Succeeded.ShouldBeTrue();

        // The confirmation of an entry that a racing execution thought it had written
        // arrives after the cancellation: Cancelled is terminal (FR-013d).
        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var handler = scope.ServiceProvider
                .GetRequiredService<INotificationHandler<JournalEntryPosted>>();

            await handler.Handle(new JournalEntryPosted
            {
                SourceEntityId = operationId,
                OccurredAt = DateTimeOffset.UtcNow,
                JournalEntryId = 1,
                SourceType = AssetOperationHistory.LedgerSourceType,
                SourceId = operationId,
                SourceAttempt = AssetOperationLedgerSource.AttemptFor(AssetJournalEntryType.Recognition),
                SourceOperation = AssetOperationLedgerSource.Create
            }, CancellationToken.None);
        }

        await AssertNeverReachedTheLedgerAsync(operationId);
    }

    // ── Helpers ─────────────────────────────────────────────────────────────

    /// <summary>
    /// A receipt through create → line → submit, approved by a second authorised user
    /// so the current user when it returns is the one holding execute and cancel.
    /// </summary>
    private async Task<int> CreateApprovedReceiptAsync()
    {
        var create = await TestApp.SendAsync(new CreateReceiptCommand(
            DateOnly.FromDateTime(DateTime.UtcNow),
            AssetReceiptSource.InventoryIssue,
            _locationId,
            _employeeId,
            SourcePurchaseOrderId: null,
            SourcePartyId: null,
            HandoverReference: null,
            Notes: "سباق الإلغاء والترحيل"));
        create.Succeeded.ShouldBeTrue();

        var operationId = create.Value;

        var addLine = await TestApp.SendAsync(new AddReceiptLineCommand(
            operationId,
            SourceStockTransactionId: _stockTransactionId,
            SourcePurchaseOrderDetailId: null,
            Description: "وحدة مستلمة",
            SerialNumber: "SN-CXL-01",
            Notes: null));
        addLine.Succeeded.ShouldBeTrue();

        var submit = await TestApp.SendAsync(new SubmitOperationCommand(
            operationId, await RowVersionOfAsync(operationId)));
        submit.Succeeded.ShouldBeTrue();

        await AssetTestFixtures.RunAsUserWithPermissionsAsync(
            "assets.cancel.approver@local",
            PermissionCodes.AssetReceiptsApprove,
            PermissionCodes.AssetReceiptsExecute,
            PermissionCodes.AssetReceiptsCancel);

        var approve = await TestApp.SendAsync(new ApproveOperationCommand(
            operationId, await RowVersionOfAsync(operationId), Comments: "معتمد"));
        approve.Succeeded.ShouldBeTrue();

        return operationId;
    }

    private static async Task PublishPostingRequestAsync(AssetOperation operation)
    {
        var effect = operation.RequiredEffect();

        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var handler = scope.ServiceProvider
            .GetRequiredService<INotificationHandler<AssetOperationPostingRequested>>();

        await handler.Handle(new AssetOperationPostingRequested
        {
            SourceEntityId = operation.Id,
            AssetOperationId = operation.Id,
            Effect = effect,
            SourceAttempt = AssetOperationLedgerSource.AttemptFor(effect),
            SourceOperation = AssetOperationLedgerSource.Create,
            FiscalPeriodId = operation.FiscalPeriodId,
            OperationDate = operation.OperationDate,
            Lines = []
        }, CancellationToken.None);
    }

    /// <summary>Neither side of the race reached the ledger, and the document is cancelled.</summary>
    private static async Task AssertNeverReachedTheLedgerAsync(int operationId)
    {
        var journals = await TestApp.WhereAsync<JournalEntry>(
            e => e.SourceId == operationId && e.SourceType == "AssetOperation");
        journals.ShouldBeEmpty("a cancelled operation is never given an entry (FR-013d)");

        var requests = await TestApp.WhereAsync<OutboxMessage>(
            m => m.AggregateId == operationId.ToString()
                && m.TypeName.Contains("AssetOperationPostingRequested", StringComparison.Ordinal));
        requests.ShouldBeEmpty("cancel won, so no posting was ever asked for (FR-013c)");

        var operation = await OperationOfAsync(operationId);
        operation.Status.ShouldBe(AssetOperationStatus.Cancelled);
        operation.ExecutedAt.ShouldBeNull();
        operation.ExecutedById.ShouldBeNull();
    }

    /// <summary>Posting started first: the message exists in the outbox and the cancellation did not land.</summary>
    private static async Task AssertPostingOwnsTheOperationAsync(int operationId)
    {
        var requests = await TestApp.WhereAsync<OutboxMessage>(
            m => m.AggregateId == operationId.ToString()
                && m.TypeName.Contains("AssetOperationPostingRequested", StringComparison.Ordinal));
        requests.ShouldNotBeEmpty("the outbox is the discriminator (FR-013c)");

        var operation = await OperationOfAsync(operationId);
        operation.Status.ShouldNotBe(AssetOperationStatus.Cancelled);
        operation.ExecutedAt.ShouldNotBeNull();
    }

    private static async Task<AssetOperation> OperationOfAsync(int operationId)
    {
        var operation = await TestApp.FindAsync<AssetOperation>(operationId);
        operation.ShouldNotBeNull();
        return operation!;
    }

    private static async Task<byte[]> RowVersionOfAsync(int operationId) =>
        (await OperationOfAsync(operationId)).RowVersion;
}
