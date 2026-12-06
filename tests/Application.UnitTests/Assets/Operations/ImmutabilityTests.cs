using ERP_Government.Application.Assets.Operations.Commands.ApproveOperation;
using ERP_Government.Application.Assets.Operations.Commands.CancelOperation;
using ERP_Government.Application.Assets.Operations.Commands.ExecuteOperation;
using ERP_Government.Application.Assets.Operations.Commands.ReturnOperationForCorrection;
using ERP_Government.Application.Assets.Operations.Commands.SubmitOperation;
using ERP_Government.Application.Assets.Operations.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Security.Common;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Security.Entities;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets.Operations;

/// <summary>
/// FR-099 / FR-022: the facts of an executed operation are final — neither the
/// operation nor any line of it may be edited or deleted once it has run.
/// </summary>
/// <remarks>
/// There is no delete command for operations today, so deletion is proved at the one
/// place every such path has to pass: <see cref="OperationInvariants.EnsureMutable"/>.
/// The lifecycle commands prove the editing half from the outside.
/// </remarks>
[TestFixture]
public class ImmutabilityTests
{
    private const int PreparerId = 10;
    private const int ApproverId = 20;
    private const int ReviewerId = 30;

    private AssetOperationTestData _data = null!;

    [SetUp]
    public void SetUp() => _data = new AssetOperationTestData();

    [TearDown]
    public void TearDown() => _data.Dispose();

    [TestCase(AssetOperationStatus.Draft)]
    [TestCase(AssetOperationStatus.Submitted)]
    [TestCase(AssetOperationStatus.Approved)]
    [TestCase(AssetOperationStatus.Cancelled)]
    public void AnOperationThatHasNotExecuted_MayStillBeEdited(AssetOperationStatus status)
    {
        var operation = _data.Operation(status: status);

        OperationInvariants.EnsureMutable(operation).ShouldBeNull();
    }

    [Test]
    public void ACompletedOperation_IsRefusedForEditAndDelete()
    {
        var operation = _data.Operation(
            type: AssetOperationType.Transfer,
            status: AssetOperationStatus.Completed,
            executedById: ApproverId);

        var result = OperationInvariants.EnsureMutable(operation);

        result.ShouldNotBeNull();
        result!.Code.ShouldBe(ErrorCodes.Assets.OperationImmutable);
        result.Category.ShouldBe(ErrorCategory.BusinessRule);
        result.Message.ShouldNotBeNullOrWhiteSpace();
    }

    [Test]
    public void AReversedOperation_IsAlsoRefusedForEditAndDelete()
    {
        // A reversal only exists for an operation that ran, so Reversed carries the
        // same final facts as Completed.
        var operation = _data.Operation(
            type: AssetOperationType.Transfer,
            status: AssetOperationStatus.Reversed,
            executedById: ApproverId);

        var result = OperationInvariants.EnsureMutable(operation);

        result.ShouldNotBeNull();
        result!.Code.ShouldBe(ErrorCodes.Assets.OperationImmutable);
    }

    [Test]
    public void ALineOfACompletedOperation_CannotBeEditedOrDeletedEither()
    {
        // Line commands hold their parent before they touch a line; this is what they
        // are given, and what they must refuse on.
        var operation = _data.Operation(
            type: AssetOperationType.Receipt,
            status: AssetOperationStatus.Completed,
            executedById: ApproverId);

        var result = OperationInvariants.EnsureMutable(operation);

        result.ShouldNotBeNull();
        result!.Code.ShouldBe(ErrorCodes.Assets.OperationImmutable);
    }

    [TestCase(Lifecycle.Submit, ErrorCodes.Assets.OperationNotSubmittable)]
    [TestCase(Lifecycle.Approve, ErrorCodes.Assets.OperationNotSubmittable)]
    [TestCase(Lifecycle.Return, ErrorCodes.Assets.OperationNotSubmittable)]
    [TestCase(Lifecycle.Cancel, ErrorCodes.Assets.OperationNotCancellable)]
    [TestCase(Lifecycle.Execute, ErrorCodes.Assets.OperationNotSubmittable)]
    public async Task EveryLifecycleCommand_RefusesToChangeACompletedOperation(
        Lifecycle lifecycle, string expectedCode)
    {
        var operation = _data.Operation(
            type: AssetOperationType.Receipt,
            status: AssetOperationStatus.Completed,
            createdBy: PreparerId.ToString(),
            approvedById: ApproverId,
            executedById: ApproverId);
        operation.Reason = "منفذة";
        _data.Context.SaveChanges();
        var before = SnapshotOf(operation);

        var result = await RunAsync(lifecycle, operation);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(expectedCode);
        StatusOf(operation).ShouldBe(AssetOperationStatus.Completed);
        SnapshotOf(operation).ShouldBe(before, "nothing on the row may move (FR-099)");
        _data.Table<ApprovalHistory>().ShouldBeEmpty();
    }

    public enum Lifecycle
    {
        Submit,
        Approve,
        Return,
        Cancel,
        Execute
    }

    // ── Helpers ─────────────────────────────────────────────────────────────

    private Task<Result> RunAsync(Lifecycle lifecycle, AssetOperation operation)
    {
        var version = (byte[])operation.RowVersion.Clone();
        var identity = _data.Identity.Object;
        var ct = CancellationToken.None;

        return lifecycle switch
        {
            Lifecycle.Submit => new SubmitOperationCommandHandler(
                    _data.Context, identity, AssetOperationTestData.User(PreparerId))
                .Handle(new SubmitOperationCommand(operation.Id, version), ct),

            Lifecycle.Approve => new ApproveOperationCommandHandler(
                    _data.Context, identity, AssetOperationTestData.User(ApproverId))
                .Handle(new ApproveOperationCommand(operation.Id, version, Comments: null), ct),

            Lifecycle.Return => new ReturnOperationForCorrectionCommandHandler(
                    _data.Context, identity, AssetOperationTestData.User(ReviewerId),
                    new ApprovalService(_data.Context))
                .Handle(
                    new ReturnOperationForCorrectionCommand(operation.Id, version, "سبب الإعادة"), ct),

            Lifecycle.Cancel => new CancelOperationCommandHandler(
                    _data.Context, identity, AssetOperationTestData.User(ApproverId))
                .Handle(new CancelOperationCommand(operation.Id, version, "سبب الإلغاء"), ct),

            Lifecycle.Execute => new ExecuteOperationCommandHandler(
                    _data.Context, identity, AssetOperationTestData.User(ApproverId))
                .Handle(new ExecuteOperationCommand(operation.Id, version), ct),

            _ => throw new ArgumentOutOfRangeException(nameof(lifecycle), lifecycle, null)
        };
    }

    private (string Status, string? Reason, int? ApprovedBy, int? ExecutedBy) SnapshotOf(
        AssetOperation operation)
    {
        var row = _data.Context.AssetOperations.AsNoTracking()
            .Single(o => o.Id == operation.Id);

        return (row.Status.ToString(), row.Reason, row.ApprovedById, row.ExecutedById);
    }

    private AssetOperationStatus StatusOf(AssetOperation operation) =>
        _data.Context.AssetOperations.AsNoTracking()
            .Single(o => o.Id == operation.Id)
            .Status;
}
