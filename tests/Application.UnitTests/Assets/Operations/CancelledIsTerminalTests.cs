using ERP_Government.Application.Assets.Operations.Commands.ApproveOperation;
using ERP_Government.Application.Assets.Operations.Commands.CancelOperation;
using ERP_Government.Application.Assets.Operations.Commands.ExecuteOperation;
using ERP_Government.Application.Assets.Operations.Commands.ReturnOperationForCorrection;
using ERP_Government.Application.Assets.Operations.Commands.SubmitOperation;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Security.Entities;
using ERP_Government.Application.Security.Common;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets.Operations;

/// <summary>
/// FR-013d: <c>Cancelled</c> is terminal — every outgoing transition is refused, and
/// in particular the operation can never reach <c>Completed</c> whatever an execution
/// or a late processing attempt says.
/// </summary>
[TestFixture]
public class CancelledIsTerminalTests
{
    private const int ApproverId = 20;

    /// <summary>The shared lifecycle commands, each of which is an outgoing edge.</summary>
    public enum Lifecycle
    {
        Submit,
        Approve,
        Return,
        Cancel,
        Execute
    }

    private AssetOperationTestData _data = null!;

    [SetUp]
    public void SetUp() => _data = new AssetOperationTestData();

    [TearDown]
    public void TearDown() => _data.Dispose();

    [TestCase(Lifecycle.Submit, ErrorCodes.Assets.OperationNotSubmittable)]
    [TestCase(Lifecycle.Approve, ErrorCodes.Assets.OperationNotSubmittable)]
    [TestCase(Lifecycle.Return, ErrorCodes.Assets.OperationNotSubmittable)]
    [TestCase(Lifecycle.Cancel, ErrorCodes.Assets.OperationNotCancellable)]
    [TestCase(Lifecycle.Execute, ErrorCodes.Assets.OperationCancelled)]
    public async Task EveryOutgoingTransition_OutOfCancelled_IsRefused(
        Lifecycle lifecycle, string expectedCode)
    {
        var operation = _data.Operation(
            type: AssetOperationType.Receipt, status: AssetOperationStatus.Cancelled);
        operation.Reason = "أُلغيت";
        _data.Context.SaveChanges();

        var result = await RunAsync(lifecycle, operation);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(expectedCode);
        StatusOf(operation).ShouldBe(AssetOperationStatus.Cancelled);
    }

    [Test]
    public async Task Cancelled_NeverReachesCompleted_FromAnExecutionAttempt()
    {
        // The only command that would write Completed is execution, and it reads the
        // status before it reads anything else.
        var operation = _data.Operation(
            type: AssetOperationType.Transfer, status: AssetOperationStatus.Cancelled);
        _data.LineFor(operation);

        var result = await RunAsync(Lifecycle.Execute, operation);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.OperationCancelled);
        StatusOf(operation).ShouldBe(AssetOperationStatus.Cancelled);
        ExecutedByOf(operation).ShouldBeNull();
        ExecutedAtOf(operation).ShouldBeNull();
        _data.Table<ApprovalHistory>().ShouldBeEmpty();
    }

    [Test]
    public async Task Cancelled_IsNotCancellableTwice()
    {
        // A second cancellation is a refusal, not a second decision in the history.
        var operation = _data.Operation(status: AssetOperationStatus.Cancelled);

        var result = await RunAsync(Lifecycle.Cancel, operation);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.OperationNotCancellable);
        _data.Table<ApprovalHistory>().ShouldBeEmpty();
    }

    [Test]
    public async Task Cancelled_KeepsTheReasonOfTheCancellationThatEndedIt()
    {
        var operation = _data.Operation(status: AssetOperationStatus.Cancelled);
        operation.Reason = "قرار الإلغاء";
        _data.Context.SaveChanges();

        var result = await RunAsync(Lifecycle.Approve, operation);

        result.Succeeded.ShouldBeFalse();
        ReasonOf(operation).ShouldBe("قرار الإلغاء");
    }

    // ── Helpers ─────────────────────────────────────────────────────────────

    private Task<Result> RunAsync(Lifecycle lifecycle, AssetOperation operation)
    {
        var version = (byte[])operation.RowVersion.Clone();
        var user = AssetOperationTestData.User(ApproverId);
        var identity = _data.Identity.Object;
        var ct = CancellationToken.None;

        return lifecycle switch
        {
            Lifecycle.Submit => new SubmitOperationCommandHandler(_data.Context, identity, user)
                .Handle(new SubmitOperationCommand(operation.Id, version), ct),

            Lifecycle.Approve => new ApproveOperationCommandHandler(_data.Context, identity, user)
                .Handle(new ApproveOperationCommand(operation.Id, version, Comments: null), ct),

            Lifecycle.Return => new ReturnOperationForCorrectionCommandHandler(
                    _data.Context, identity, user, new ApprovalService(_data.Context))
                .Handle(
                    new ReturnOperationForCorrectionCommand(operation.Id, version, "سبب الإعادة"), ct),

            Lifecycle.Cancel => new CancelOperationCommandHandler(_data.Context, identity, user)
                .Handle(new CancelOperationCommand(operation.Id, version, "سبب الإلغاء"), ct),

            Lifecycle.Execute => new ExecuteOperationCommandHandler(_data.Context, identity, user)
                .Handle(new ExecuteOperationCommand(operation.Id, version), ct),

            _ => throw new ArgumentOutOfRangeException(nameof(lifecycle), lifecycle, null)
        };
    }

    private AssetOperationStatus StatusOf(AssetOperation operation) =>
        _data.Context.AssetOperations.AsNoTracking()
            .Single(o => o.Id == operation.Id)
            .Status;

    private string? ReasonOf(AssetOperation operation) =>
        _data.Context.AssetOperations.AsNoTracking()
            .Single(o => o.Id == operation.Id)
            .Reason;

    private int? ExecutedByOf(AssetOperation operation) =>
        _data.Context.AssetOperations.AsNoTracking()
            .Single(o => o.Id == operation.Id)
            .ExecutedById;

    private DateTimeOffset? ExecutedAtOf(AssetOperation operation) =>
        _data.Context.AssetOperations.AsNoTracking()
            .Single(o => o.Id == operation.Id)
            .ExecutedAt;
}
