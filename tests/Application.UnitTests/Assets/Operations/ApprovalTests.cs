using ERP_Government.Application.Assets.Operations.Commands.ApproveOperation;
using ERP_Government.Application.Assets.Operations.Commands.ExecuteOperation;
using ERP_Government.Application.Assets.Operations.Commands.SubmitOperation;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Security.Enums;
using Microsoft.EntityFrameworkCore;
using Moq;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets.Operations;

/// <summary>
/// Approval is gated by the named per-type permission only. DEP-039 removed the
/// separation-of-duties rule that refused the preparer and the current-cycle
/// submitter.
/// </summary>
[TestFixture]
public class ApprovalTests
{
    private const int PreparerId = 10;
    private const int ApproverId = 20;

    private AssetOperationTestData _data = null!;

    [SetUp]
    public void SetUp() => _data = new AssetOperationTestData();

    [TearDown]
    public void TearDown() => _data.Dispose();

    [Test]
    public async Task Approve_ByADifferentUser_Succeeds()
    {
        var operation = _data.Operation(status: AssetOperationStatus.Submitted, createdBy: PreparerId.ToString());

        var result = await ApproveAsync(operation, ApproverId);

        result.Succeeded.ShouldBeTrue();
        StatusOf(operation).ShouldBe(AssetOperationStatus.Approved);
        operation.ApprovedById.ShouldBe(ApproverId);
    }

    [Test]
    public async Task Approve_ByThePreparer_Succeeds()
    {
        var operation = _data.Operation(status: AssetOperationStatus.Submitted, createdBy: ApproverId.ToString());

        var result = await ApproveAsync(operation, ApproverId);

        result.Succeeded.ShouldBeTrue();
        StatusOf(operation).ShouldBe(AssetOperationStatus.Approved);
        operation.ApprovedById.ShouldBe(ApproverId);
    }

    [Test]
    public async Task Approve_ByACurrentCycleSubmitter_Succeeds()
    {
        var operation = _data.Operation(status: AssetOperationStatus.Submitted, createdBy: PreparerId.ToString());
        _data.Decision(operation, ApprovalAction.Submit, ApproverId);

        var result = await ApproveAsync(operation, ApproverId);

        result.Succeeded.ShouldBeTrue();
        StatusOf(operation).ShouldBe(AssetOperationStatus.Approved);
    }

    [Test]
    public async Task Approve_ByTheSubmitterWhoIsNotThePreparer_Succeeds()
    {
        var submitterId = 30;
        var operation = _data.Operation(status: AssetOperationStatus.Draft, createdBy: PreparerId.ToString());
        _data.LineFor(operation);

        var submitted = await SubmitAsync(operation, submitterId);
        submitted.Succeeded.ShouldBeTrue();

        var result = await ApproveAsync(operation, submitterId);

        result.Succeeded.ShouldBeTrue();
        StatusOf(operation).ShouldBe(AssetOperationStatus.Approved);
        operation.ApprovedById.ShouldBe(submitterId);
    }

    [Test]
    public async Task Approve_ByAnUnknownUser_IsRefused()
    {
        var operation = _data.Operation(status: AssetOperationStatus.Submitted, createdBy: PreparerId.ToString());
        var unknownUser = new Mock<IUser>().Object;

        var result = await ApproveAsync(operation, userId: null, user: unknownUser);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Request.Forbidden);
        result.Category.ShouldBe(ErrorCategory.Authorization);
        (result.Message ?? string.Empty).ShouldContain("غير معروف");
        StatusOf(operation).ShouldBe(AssetOperationStatus.Submitted);
    }

    [Test]
    public async Task Execute_AfterAnotherUserApproved_IsAllowed()
    {
        var operation = _data.Operation(
            type: AssetOperationType.Transfer,
            status: AssetOperationStatus.Approved,
            createdBy: PreparerId.ToString(),
            approvedById: ApproverId);
        _data.LineFor(operation);

        var result = await ExecuteAsync(operation, PreparerId);

        result.Succeeded.ShouldBeTrue();
        StatusOf(operation).ShouldBe(AssetOperationStatus.Completed);
        operation.ExecutedById.ShouldBe(PreparerId);
    }

    // ── Helpers ─────────────────────────────────────────────────────────────

    private Task<Result> ApproveAsync(AssetOperation operation, int? userId, IUser? user = null)
    {
        var handler = new ApproveOperationCommandHandler(
            _data.Context, _data.Identity.Object, user ?? AssetOperationTestData.User(userId!.Value));

        return handler.Handle(
            new ApproveOperationCommand(operation.Id, (byte[])operation.RowVersion.Clone(), Comments: null),
            CancellationToken.None);
    }

    private Task<Result> SubmitAsync(AssetOperation operation, int userId)
    {
        var handler = new SubmitOperationCommandHandler(
            _data.Context, _data.Identity.Object, AssetOperationTestData.User(userId));

        return handler.Handle(
            new SubmitOperationCommand(operation.Id, (byte[])operation.RowVersion.Clone()),
            CancellationToken.None);
    }

    private Task<Result> ExecuteAsync(AssetOperation operation, int userId)
    {
        var handler = new ExecuteOperationCommandHandler(
            _data.Context, _data.Identity.Object, AssetOperationTestData.User(userId));

        return handler.Handle(
            new ExecuteOperationCommand(operation.Id, (byte[])operation.RowVersion.Clone()),
            CancellationToken.None);
    }

    private AssetOperationStatus StatusOf(AssetOperation operation) =>
        _data.Context.AssetOperations.AsNoTracking()
            .Single(o => o.Id == operation.Id)
            .Status;
}
