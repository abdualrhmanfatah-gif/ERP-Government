using ERP_Government.Application.Assets.Operations.Commands.ApproveOperation;
using ERP_Government.Application.Assets.Operations.Commands.ExecuteOperation;
using ERP_Government.Application.Assets.Operations.Commands.SubmitOperation;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Security.Entities;
using ERP_Government.Domain.Security.Enums;
using Microsoft.EntityFrameworkCore;
using Moq;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets.Operations;

/// <summary>
/// FR-113: separation of duties on approval — the approver must be neither the
/// preparer of the document nor anyone who modified it in the review cycle that is
/// now under review. Both branches live in <c>ApproveOperationCommand</c> and are
/// exercised against the real handler.
/// </summary>
[TestFixture]
public class ApprovalSeparationOfDutiesTests
{
    private const int PreparerId = 10;
    private const int ApproverId = 20;
    private const int ReviewerId = 30;

    private AssetOperationTestData _data = null!;

    [SetUp]
    public void SetUp() => _data = new AssetOperationTestData();

    [TearDown]
    public void TearDown() => _data.Dispose();

    [Test]
    public async Task Approve_ByADifferentUser_Succeeds()
    {
        // The control case: separation of duties only ever refuses the parties named
        // in FR-113, never an unrelated approver.
        var operation = _data.Operation(status: AssetOperationStatus.Submitted, createdBy: PreparerId.ToString());

        var result = await ApproveAsync(operation, ApproverId);

        result.Succeeded.ShouldBeTrue();
        StatusOf(operation).ShouldBe(AssetOperationStatus.Approved);
        operation.ApprovedById.ShouldBe(ApproverId);
    }

    [Test]
    public async Task Approve_ByThePreparer_IsRefused()
    {
        var operation = _data.Operation(status: AssetOperationStatus.Submitted, createdBy: ApproverId.ToString());

        var result = await ApproveAsync(operation, ApproverId);

        IsRefused(result, "اعتماده بنفسه");
        StatusOf(operation).ShouldBe(AssetOperationStatus.Submitted);
        operation.ApprovedById.ShouldBeNull();
        _data.Table<ApprovalHistory>().ShouldBeEmpty();
    }

    [Test]
    public async Task Approve_ByACurrentCycleSubmitter_IsRefused()
    {
        // The row a real submission writes, seeded directly so the refusal is tied to
        // the guard rather than to the submit path (the same refusal is proved end to
        // end by Approve_ByTheSubmitterWhoIsNotThePreparer_IsRefused below).
        var operation = _data.Operation(status: AssetOperationStatus.Submitted, createdBy: PreparerId.ToString());
        _data.Decision(operation, ApprovalAction.Submit, ApproverId);

        var result = await ApproveAsync(operation, ApproverId);

        IsRefused(result, "النسخة");
        StatusOf(operation).ShouldBe(AssetOperationStatus.Submitted);
        operation.ApprovedById.ShouldBeNull();
    }

    [Test]
    public async Task Approve_ByAReturnerOfAnEarlierCycle_IsAllowed()
    {
        // The rule is scoped to the cycle under review: a return from the previous
        // cycle does not taint the approver of the resubmitted document.
        var operation = _data.Operation(status: AssetOperationStatus.Submitted, createdBy: PreparerId.ToString());
        _data.Decision(operation, ApprovalAction.Return, ReviewerId, reason: "سابقة من دورة سابقة");

        var result = await ApproveAsync(operation, ReviewerId);

        result.Succeeded.ShouldBeTrue();
        StatusOf(operation).ShouldBe(AssetOperationStatus.Approved);
        operation.ApprovedById.ShouldBe(ReviewerId);
    }

    [Test]
    public async Task Approve_ByAnUnknownUser_IsRefused()
    {
        // IUser without an Id: the guard fails closed rather than guessing a user.
        var operation = _data.Operation(status: AssetOperationStatus.Submitted, createdBy: PreparerId.ToString());
        var unknownUser = new Mock<IUser>().Object;

        var result = await ApproveAsync(operation, userId: null, user: unknownUser);

        IsRefused(result, "غير معروف");
        StatusOf(operation).ShouldBe(AssetOperationStatus.Submitted);
    }

    [Test]
    public async Task Execute_AfterAnotherUserApproved_IsAllowed()
    {
        // FR-113's second clause: separation of duties binds the approval decision,
        // not execution — the preparer may still execute a document someone else
        // approved.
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

    [Test]
    public async Task Approve_ByTheSubmitterWhoIsNotThePreparer_IsRefused()
    {
        // FR-113 end to end: someone other than the preparer submits the document and
        // then tries to approve that very submission.
        var submitterId = ReviewerId;
        var operation = _data.Operation(status: AssetOperationStatus.Draft, createdBy: PreparerId.ToString());
        _data.LineFor(operation);

        var submitted = await SubmitAsync(operation, submitterId);
        submitted.Succeeded.ShouldBeTrue();

        var result = await ApproveAsync(operation, submitterId);

        IsRefused(result, "النسخة");
        StatusOf(operation).ShouldBe(AssetOperationStatus.Submitted);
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

    private static void IsRefused(Result result, string? expectedMessageFragment = null)
    {
        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Request.Forbidden);
        result.Category.ShouldBe(ErrorCategory.Authorization);

        if (expectedMessageFragment is not null)
            (result.Message ?? string.Empty).ShouldContain(expectedMessageFragment);
    }

    private AssetOperationStatus StatusOf(AssetOperation operation) =>
        _data.Context.AssetOperations.AsNoTracking()
            .Single(o => o.Id == operation.Id)
            .Status;
}
