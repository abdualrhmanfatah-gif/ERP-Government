using ERP_Government.Application.Assets.Operations.Commands.ApproveOperation;
using ERP_Government.Application.Assets.Operations.Commands.CancelOperation;
using ERP_Government.Application.Assets.Operations.Commands.ReturnOperationForCorrection;
using ERP_Government.Application.Assets.Operations.Commands.SubmitOperation;
using ERP_Government.Application.Assets.Operations.Common;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Application.Security.Common;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Security.Entities;
using ERP_Government.Domain.Security.Enums;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets.Operations;

/// <summary>
/// FR-013b: the permanent approval history of an asset operation — who decided what,
/// when, why, and under which evaluated rule — kept across every review cycle rather
/// than overwritten by the next submission.
/// </summary>
[TestFixture]
public class ApprovalHistoryRecordingTests
{
    private const int PreparerId = 10;
    private const int ApproverId = 20;
    private const int ReviewerId = 30;

    private AssetOperationTestData _data = null!;

    [SetUp]
    public void SetUp()
    {
        _data = new AssetOperationTestData();
        EnsureUser(PreparerId, ApproverId, ReviewerId);
    }

    [TearDown]
    public void TearDown() => _data.Dispose();

    [Test]
    public async Task Return_WritesTheDecisionWithDeciderTimeReasonAndRuleSnapshot()
    {
        var operation = _data.Operation(status: AssetOperationStatus.Submitted);
        var before = DateTimeOffset.UtcNow;

        var result = await ReturnAsync(operation, ReviewerId, "  ناقص مستند الصرف  ");

        result.Succeeded.ShouldBeTrue();

        var decision = _data.Table<ApprovalHistory>().ShouldHaveSingleItem();
        decision.DocumentType.ShouldBe(AssetOperationHistory.DocumentType);
        decision.DocumentId.ShouldBe(operation.Id);
        decision.Action.ShouldBe(ApprovalAction.Return);
        decision.ApproverUserId.ShouldBe(ReviewerId);
        decision.DecisionAt.ShouldBeGreaterThanOrEqualTo(before);
        decision.DecisionAt.ShouldBeLessThanOrEqualTo(DateTimeOffset.UtcNow);
        decision.Reason.ShouldBe("ناقص مستند الصرف");
        decision.Decision.ShouldBe("ReturnedForCorrection");

        // The rule that was actually enforced: the named return-for-correction
        // permission for this operation type (FR-111), both as the row's required role
        // and inside the snapshot the record was taken under.
        var permission = AssetOperationPermissions.For(
            operation.OperationType, AssetOperationAction.ReturnForCorrection);
        decision.RequiredRole.ShouldBe(permission);
        decision.EvaluationSnapshot.ShouldNotBeNullOrWhiteSpace();
        decision.EvaluationSnapshot.ShouldContain(permission);
        decision.EvaluationSnapshot.ShouldContain("Sequence");
    }

    [Test]
    public async Task Submission_WritesASubmitDecisionForTheCurrentCycle()
    {
        // FR-113 depends on this row: the approver's separation-of-duties check reads
        // the submitter of the cycle now under review.
        var operation = _data.Operation(createdBy: PreparerId.ToString());
        _data.LineFor(operation);

        var result = await SubmitAsync(operation, ApproverId);

        result.Succeeded.ShouldBeTrue();

        var decision = _data.Table<ApprovalHistory>().ShouldHaveSingleItem();
        decision.DocumentType.ShouldBe(AssetOperationHistory.DocumentType);
        decision.DocumentId.ShouldBe(operation.Id);
        decision.Action.ShouldBe(ApprovalAction.Submit);
        decision.ApproverUserId.ShouldBe(ApproverId);
        decision.DecisionAt.ShouldBeGreaterThan(default(DateTimeOffset));
        var snapshot = decision.EvaluationSnapshot;
        snapshot.ShouldNotBeNull();
        snapshot!.ShouldContain(AssetOperationPermissions.For(
            operation.OperationType, AssetOperationAction.Submit));
    }

    [Test]
    public async Task EveryReviewCycleIsKept_AndEachSubmissionStartsANewOne()
    {
        var operation = _data.Operation(createdBy: PreparerId.ToString());
        _data.LineFor(operation);

        var firstSubmit = await SubmitAsync(operation, PreparerId);
        firstSubmit.Succeeded.ShouldBeTrue();

        var returned = await ReturnAsync(operation, ReviewerId, "مستند ناقص");
        returned.Succeeded.ShouldBeTrue();

        var resubmit = await SubmitAsync(operation, PreparerId);
        resubmit.Succeeded.ShouldBeTrue();

        var history = _data.Table<ApprovalHistory>();
        history.Count.ShouldBe(3, "nothing in the review history is overwritten (FR-013b)");
        history.ShouldAllBe(h => h.DocumentType == AssetOperationHistory.DocumentType);
        history.ShouldAllBe(h => h.DocumentId == operation.Id);

        var ordered = history.OrderBy(h => h.Id).ToList();
        ordered[0].Action.ShouldBe(ApprovalAction.Submit);
        ordered[1].Action.ShouldBe(ApprovalAction.Return);
        ordered[2].Action.ShouldBe(ApprovalAction.Submit);

        // A fresh cycle: the resubmitted document is un-approved, and the step counter
        // shows the second cycle rather than a continuation of the first.
        ordered[2].ApprovalStep.ShouldBeGreaterThan(ordered[0].ApprovalStep);
        StatusOf(operation).ShouldBe(AssetOperationStatus.Submitted);
        ApprovedByOf(operation).ShouldBeNull();
        ApprovedAtOf(operation).ShouldBeNull();
    }

    [Test]
    public async Task AnApprovalRecordedInAnEarlierCycle_DoesNotApproveTheResubmittedVersion()
    {
        // History never drives the document: only the row does. An approval decision
        // carried in the record of an earlier cycle leaves the resubmitted operation
        // firmly un-approved until someone approves it again (FR-013b).
        var operation = _data.Operation(status: AssetOperationStatus.Draft, createdBy: PreparerId.ToString());
        _data.LineFor(operation);
        _data.Decision(operation, ApprovalAction.Approve, ApproverId, approvalStep: 1);

        var submitted = await SubmitAsync(operation, PreparerId);
        submitted.Succeeded.ShouldBeTrue();

        StatusOf(operation).ShouldBe(AssetOperationStatus.Submitted);
        ApprovedByOf(operation).ShouldBeNull();
        ApprovedAtOf(operation).ShouldBeNull();

        var approveHandler = new ApproveOperationCommandHandler(
            _data.Context, _data.Identity.Object, AssetOperationTestData.User(ApproverId));
        var approved = await approveHandler.Handle(
            new ApproveOperationCommand(
                operation.Id, (byte[])operation.RowVersion.Clone(), Comments: null),
            CancellationToken.None);

        approved.Succeeded.ShouldBeTrue();
        ApprovedByOf(operation).ShouldBe(ApproverId);
    }

    [Test]
    public async Task ARefusedReturn_WritesNoDecision()
    {
        var operation = _data.Operation(status: AssetOperationStatus.Submitted);

        var missingReason = await ReturnAsync(operation, ReviewerId, "   ");
        missingReason.Succeeded.ShouldBeFalse();

        _data.Deny(PermissionCodes.AssetReceiptsReturnForCorrection);
        var unauthorised = await ReturnAsync(operation, ReviewerId, "سبب");
        unauthorised.Succeeded.ShouldBeFalse();

        _data.Table<ApprovalHistory>().ShouldBeEmpty();
    }

    [Test]
    public async Task Cancellation_RecordsItsOwnDecisionDistinctFromAReturn()
    {
        // T090: cancellation is a separate procedure with its own decision, not a
        // return-for-correction wearing another name.
        var operation = _data.Operation(status: AssetOperationStatus.Approved);

        var result = await CancelAsync(operation, ApproverId, "أُلغيت بقرار المديرية");

        result.Succeeded.ShouldBeTrue();

        var decision = _data.Table<ApprovalHistory>().ShouldHaveSingleItem();
        decision.Action.ShouldBe(ApprovalAction.Cancel);
        decision.Decision.ShouldBe("Cancelled");
        decision.Reason.ShouldBe("أُلغيت بقرار المديرية");
        decision.RequiredRole.ShouldBe(AssetOperationPermissions.For(
            operation.OperationType, AssetOperationAction.Cancel));
        decision.ApprovalStep.ShouldBe(0, "a cancellation is not an approval step");
    }

    // ── Helpers ─────────────────────────────────────────────────────────────

    private Task<Result> SubmitAsync(AssetOperation operation, int userId) =>
        new SubmitOperationCommandHandler(_data.Context, _data.Identity.Object, User(userId))
            .Handle(
                new SubmitOperationCommand(operation.Id, (byte[])operation.RowVersion.Clone()),
                CancellationToken.None);

    private Task<Result> ReturnAsync(AssetOperation operation, int userId, string reason) =>
        new ReturnOperationForCorrectionCommandHandler(
            _data.Context, _data.Identity.Object, User(userId), new ApprovalService(_data.Context))
            .Handle(
                new ReturnOperationForCorrectionCommand(
                    operation.Id, (byte[])operation.RowVersion.Clone(), reason),
                CancellationToken.None);

    private Task<Result> CancelAsync(AssetOperation operation, int userId, string reason) =>
        new CancelOperationCommandHandler(_data.Context, _data.Identity.Object, User(userId))
            .Handle(
                new CancelOperationCommand(
                    operation.Id, (byte[])operation.RowVersion.Clone(), reason),
                CancellationToken.None);

    private static IUser User(int id) => AssetOperationTestData.User(id);

    private void EnsureUser(params int[] ids)
    {
        foreach (var id in ids)
        {
            if (_data.Context.Users.Find(id) is null)
            {
                _data.Context.Users.Add(new User
                {
                    Id = id,
                    Login = $"asset.history.{id}",
                    IsActive = true
                });
            }
        }

        _data.Context.SaveChanges();
    }

    private AssetOperationStatus StatusOf(AssetOperation operation) =>
        _data.Context.AssetOperations.AsNoTracking()
            .Single(o => o.Id == operation.Id)
            .Status;

    private int? ApprovedByOf(AssetOperation operation) =>
        _data.Context.AssetOperations.AsNoTracking()
            .Single(o => o.Id == operation.Id)
            .ApprovedById;

    private DateTimeOffset? ApprovedAtOf(AssetOperation operation) =>
        _data.Context.AssetOperations.AsNoTracking()
            .Single(o => o.Id == operation.Id)
            .ApprovedAt;
}
