using ERP_Government.Application.Assets.Operations.Commands.ApproveOperation;
using ERP_Government.Application.Assets.Operations.Commands.CancelOperation;
using ERP_Government.Application.Assets.Operations.Commands.ExecuteOperation;
using ERP_Government.Application.Assets.Operations.Commands.ReturnOperationForCorrection;
using ERP_Government.Application.Assets.Operations.Commands.SubmitOperation;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Application.Security.Common;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Events.Assets;
using ERP_Government.Domain.Security.Entities;
using ERP_Government.Domain.Security.Enums;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets.Operations;

/// <summary>
/// FR-013, FR-013a, FR-014, FR-020: the lifecycle of <see cref="AssetOperationStatus"/>,
/// driven through the real command handlers — every legal cell of the transition matrix
/// and every illegal one, plus the three rules FR-013a names explicitly: a return without
/// a reason, a return by an unauthorised user, and a return racing an approval where
/// exactly one of the two wins.
/// </summary>
[TestFixture]
public class LifecycleTransitionTests
{
    private const int PreparerId = 10;
    private const int ApproverId = 20;
    private const int ReviewerId = 30;

    /// <summary>The five shared lifecycle commands (T036).</summary>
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
    public void SetUp()
    {
        _data = new AssetOperationTestData();
        EnsureUser(PreparerId, ApproverId, ReviewerId);
    }

    [TearDown]
    public void TearDown() => _data.Dispose();

    /// <summary>
    /// The deciders the return path records its decision against: the approval service
    /// resolves the author of a decision through the user table (FR-013b).
    /// </summary>
    private void EnsureUser(params int[] ids)
    {
        foreach (var id in ids)
        {
            if (_data.Context.Users.Find(id) is null)
            {
                _data.Context.Users.Add(new ERP_Government.Domain.Security.Entities.User
                {
                    Id = id,
                    Login = $"asset.lifecycle.{id}",
                    IsActive = true
                });
            }
        }

        _data.Context.SaveChanges();
    }

    // ── FR-013: the legal transitions ───────────────────────────────────────

    [Test]
    public async Task Submit_FromDraft_MovesToSubmitted()
    {
        var operation = _data.Operation();
        _data.LineFor(operation);

        var result = await RunAsync(Lifecycle.Submit, operation);

        result.Succeeded.ShouldBeTrue();
        StatusOf(operation).ShouldBe(AssetOperationStatus.Submitted);
        _data.AuthorizationRequests.ShouldContain((ApproverId, PermissionCodes.AssetReceiptsSubmit));
    }

    [Test]
    public async Task Approve_FromSubmitted_MovesToApproved_AndStampsTheDecider()
    {
        var operation = _data.Operation(status: AssetOperationStatus.Submitted, createdBy: PreparerId.ToString());

        var result = await RunAsync(Lifecycle.Approve, operation);

        result.Succeeded.ShouldBeTrue();
        StatusOf(operation).ShouldBe(AssetOperationStatus.Approved);
        operation.ApprovedById.ShouldBe(ApproverId);
        operation.ApprovedAt.HasValue.ShouldBeTrue();
    }

    [Test]
    public async Task Return_FromSubmitted_MovesToDraft_AndRecordsTheDecision()
    {
        var operation = _data.Operation(status: AssetOperationStatus.Submitted);

        var result = await RunAsync(Lifecycle.Return, operation, ReviewerId, reason: "  ناقص مستند الصرف  ");

        result.Succeeded.ShouldBeTrue();
        StatusOf(operation).ShouldBe(AssetOperationStatus.Draft);

        var decision = _data.Table<ApprovalHistory>().ShouldHaveSingleItem();
        decision.DocumentType.ShouldBe("AssetOperation");
        decision.DocumentId.ShouldBe(operation.Id);
        decision.Action.ShouldBe(ApprovalAction.Return);
        decision.ApproverUserId.ShouldBe(ReviewerId);
        decision.Reason.ShouldBe("ناقص مستند الصرف");
        decision.Decision.ShouldBe("ReturnedForCorrection");
        decision.DecisionAt.ShouldBeGreaterThan(default(DateTimeOffset));

        // The decision is stored under the rule that was actually applied — the named
        // return-for-correction permission of this operation type (FR-013b, FR-111).
        decision.RequiredRole.ShouldBe(PermissionCodes.AssetReceiptsReturnForCorrection);
        decision.EvaluationSnapshot.ShouldNotBeNullOrWhiteSpace();
        decision.EvaluationSnapshot.ShouldContain(PermissionCodes.AssetReceiptsReturnForCorrection);
        decision.EvaluationSnapshot.ShouldContain("Sequence");
    }

    [TestCase(AssetOperationStatus.Draft)]
    [TestCase(AssetOperationStatus.Submitted)]
    [TestCase(AssetOperationStatus.Approved)]
    public async Task Cancel_FromAnActiveStatus_MovesToCancelled(AssetOperationStatus status)
    {
        var operation = _data.Operation(status: status);

        var result = await RunAsync(Lifecycle.Cancel, operation, reason: "أُلغيت بقرار المديرية");

        result.Succeeded.ShouldBeTrue();
        StatusOf(operation).ShouldBe(AssetOperationStatus.Cancelled);
        operation.Reason.ShouldBe("أُلغيت بقرار المديرية");

        var decision = _data.Table<ApprovalHistory>().ShouldHaveSingleItem();
        decision.Action.ShouldBe(ApprovalAction.Cancel);
        decision.ApproverUserId.ShouldBe(ApproverId);
        decision.Reason.ShouldBe("أُلغيت بقرار المديرية");
    }

    [Test]
    public async Task Execute_OnANonFinancialType_CompletesTheOperation()
    {
        // A transfer changes custody only, so there is nothing to confirm and the
        // operation reaches Completed on execution (FR-014a).
        var operation = _data.Operation(type: AssetOperationType.Transfer, status: AssetOperationStatus.Approved);
        _data.LineFor(operation);

        var result = await RunAsync(Lifecycle.Execute, operation);

        result.Succeeded.ShouldBeTrue();
        StatusOf(operation).ShouldBe(AssetOperationStatus.Completed);
        operation.ExecutedById.ShouldBe(ApproverId);
        operation.ExecutedAt.HasValue.ShouldBeTrue();
        operation.DomainEvents.OfType<AssetOperationPostingRequested>().ShouldBeEmpty();
    }

    [Test]
    public async Task Execute_OnAFinancialType_RaisesThePostingRequestAndStaysApproved()
    {
        // FR-014a: a financially-effecting operation stays Approved until its ledger
        // effect is confirmed; execution raises the request and stamps the executor.
        var operation = _data.Operation(type: AssetOperationType.Registration, status: AssetOperationStatus.Approved);
        _data.LineFor(operation);

        var result = await RunAsync(Lifecycle.Execute, operation);

        result.Succeeded.ShouldBeTrue();
        StatusOf(operation).ShouldBe(AssetOperationStatus.Approved);
        operation.ExecutedById.ShouldBe(ApproverId);
        operation.ExecutedAt.HasValue.ShouldBeTrue();

        var request = operation.DomainEvents.OfType<AssetOperationPostingRequested>().ShouldHaveSingleItem();
        request.SourceEntityId.ShouldBe(operation.Id);
        request.AssetOperationId.ShouldBe(operation.Id);
        request.Effect.ShouldBe(AssetJournalEntryType.Recognition);
        request.SourceAttempt.ShouldBe(AssetOperationLedgerSource.AttemptFor(AssetJournalEntryType.Recognition));
    }

    [Test]
    public async Task Execute_OnACount_IsNotRefusedAsUnmapped()
    {
        var operation = _data.Operation(type: AssetOperationType.Count, status: AssetOperationStatus.Approved);
        _data.LineFor(operation);

        var result = await RunAsync(Lifecycle.Execute, operation);

        result.Code.ShouldNotBe(ErrorCodes.Request.Forbidden);
        result.Succeeded.ShouldBeTrue();
    }

    // ── FR-013: the illegal transitions ─────────────────────────────────────

    [TestCase(AssetOperationStatus.Submitted)]
    [TestCase(AssetOperationStatus.Approved)]
    [TestCase(AssetOperationStatus.Completed)]
    [TestCase(AssetOperationStatus.Cancelled)]
    [TestCase(AssetOperationStatus.Reversed)]
    public async Task Submit_OutsideDraft_IsRefused(AssetOperationStatus status)
    {
        var operation = _data.Operation(status: status);
        _data.LineFor(operation);

        var result = await RunAsync(Lifecycle.Submit, operation);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.OperationNotSubmittable);
        StatusOf(operation).ShouldBe(status);
    }

    [TestCase(AssetOperationStatus.Draft)]
    [TestCase(AssetOperationStatus.Approved)]
    [TestCase(AssetOperationStatus.Completed)]
    [TestCase(AssetOperationStatus.Cancelled)]
    [TestCase(AssetOperationStatus.Reversed)]
    public async Task Approve_OutsideSubmitted_IsRefused(AssetOperationStatus status)
    {
        var operation = _data.Operation(status: status);

        var result = await RunAsync(Lifecycle.Approve, operation);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.OperationNotSubmittable);
        StatusOf(operation).ShouldBe(status);
        operation.ApprovedById.ShouldBeNull();
    }

    [TestCase(AssetOperationStatus.Draft)]
    [TestCase(AssetOperationStatus.Approved)]
    [TestCase(AssetOperationStatus.Completed)]
    [TestCase(AssetOperationStatus.Cancelled)]
    [TestCase(AssetOperationStatus.Reversed)]
    public async Task Return_OutsideSubmitted_IsRefused(AssetOperationStatus status)
    {
        var operation = _data.Operation(status: status);

        var result = await RunAsync(Lifecycle.Return, operation, ReviewerId, reason: "سبب الإعادة");

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.OperationNotSubmittable);
        StatusOf(operation).ShouldBe(status);
        _data.Table<ApprovalHistory>().ShouldBeEmpty();
    }

    [TestCase(AssetOperationStatus.Completed)]
    [TestCase(AssetOperationStatus.Cancelled)]
    [TestCase(AssetOperationStatus.Reversed)]
    public async Task Cancel_OutsideAnActiveStatus_IsRefused(AssetOperationStatus status)
    {
        var operation = _data.Operation(status: status);

        var result = await RunAsync(Lifecycle.Cancel, operation, reason: "سبب الإلغاء");

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.OperationNotCancellable);
        StatusOf(operation).ShouldBe(status);
    }

    [TestCase(AssetOperationStatus.Draft)]
    [TestCase(AssetOperationStatus.Submitted)]
    [TestCase(AssetOperationStatus.Completed)]
    [TestCase(AssetOperationStatus.Reversed)]
    public async Task Execute_OutsideApproved_IsRefused(AssetOperationStatus status)
    {
        var operation = _data.Operation(status: status);
        _data.LineFor(operation);

        var result = await RunAsync(Lifecycle.Execute, operation);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.OperationNotSubmittable);
        StatusOf(operation).ShouldBe(status);
        operation.ExecutedById.ShouldBeNull();
    }

    [Test]
    public async Task Execute_OnACancelledOperation_IsRefusedAsCancelled()
    {
        // FR-013d: Cancelled is terminal — it can never reach Completed from here.
        var operation = _data.Operation(status: AssetOperationStatus.Cancelled);
        _data.LineFor(operation);

        var result = await RunAsync(Lifecycle.Execute, operation);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.OperationCancelled);
        StatusOf(operation).ShouldBe(AssetOperationStatus.Cancelled);
    }

    [Test]
    public async Task Submit_WithoutLines_IsRefused()
    {
        // FR-020: a line document cannot start without lines.
        var operation = _data.Operation(type: AssetOperationType.Registration);

        var result = await RunAsync(Lifecycle.Submit, operation);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.OperationHasNoLines);
        StatusOf(operation).ShouldBe(AssetOperationStatus.Draft);
    }

    [Test]
    public async Task Execute_WithoutLines_IsRefused()
    {
        var operation = _data.Operation(type: AssetOperationType.Registration, status: AssetOperationStatus.Approved);

        var result = await RunAsync(Lifecycle.Execute, operation);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.OperationHasNoLines);
        StatusOf(operation).ShouldBe(AssetOperationStatus.Approved);
        operation.ExecutedById.ShouldBeNull();
    }

    // ── FR-011/FR-111: an unknown row and a missing permission ──────────────

    [TestCase(Lifecycle.Submit, ErrorCodes.Assets.OperationNotSubmittable)]
    [TestCase(Lifecycle.Approve, ErrorCodes.Assets.OperationNotSubmittable)]
    [TestCase(Lifecycle.Return, ErrorCodes.Assets.OperationNotSubmittable)]
    [TestCase(Lifecycle.Cancel, ErrorCodes.Assets.OperationNotCancellable)]
    [TestCase(Lifecycle.Execute, ErrorCodes.Assets.OperationNotSubmittable)]
    public async Task Action_OnAnUnknownOperation_ReturnsNotFound(Lifecycle lifecycle, string expectedCode)
    {
        var unknown = new AssetOperation { Id = 999_999, RowVersion = [1, 1, 1, 1] };

        var result = await RunAsync(lifecycle, unknown, ApproverId, reason: "سبب");

        result.Succeeded.ShouldBeFalse();
        result.Category.ShouldBe(ErrorCategory.NotFound);
        result.Code.ShouldBe(expectedCode);
    }

    [TestCase(Lifecycle.Submit, PermissionCodes.AssetReceiptsSubmit, AssetOperationStatus.Draft)]
    [TestCase(Lifecycle.Approve, PermissionCodes.AssetReceiptsApprove, AssetOperationStatus.Submitted)]
    [TestCase(Lifecycle.Return, PermissionCodes.AssetReceiptsReturnForCorrection, AssetOperationStatus.Submitted)]
    [TestCase(Lifecycle.Cancel, PermissionCodes.AssetReceiptsCancel, AssetOperationStatus.Approved)]
    [TestCase(Lifecycle.Execute, PermissionCodes.AssetReceiptsExecute, AssetOperationStatus.Approved)]
    public async Task Action_WithoutItsPermission_IsForbidden(
        Lifecycle lifecycle, string permission, AssetOperationStatus status)
    {
        var operation = _data.Operation(type: AssetOperationType.Receipt, status: status);
        _data.LineFor(operation);
        _data.Deny(permission);

        var result = await RunAsync(lifecycle, operation, ApproverId, reason: "سبب الإجراء");

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Request.Forbidden);
        result.Category.ShouldBe(ErrorCategory.Authorization);
        _data.AuthorizationRequests.ShouldContain((ApproverId, permission));
        StatusOf(operation).ShouldBe(status);
    }

    [Test]
    public async Task Submit_WithAStaleRowVersion_IsRefusedAsAConflict()
    {
        var operation = _data.Operation();
        _data.LineFor(operation);
        var staleVersion = (byte[])operation.RowVersion.Clone();

        var first = await RunAsync(Lifecycle.Submit, operation, rowVersion: staleVersion);
        first.Succeeded.ShouldBeTrue();

        // A second decision on the version captured before the first commit must lose
        // instead of silently overwriting it (FR-013).
        var second = await RunAsync(Lifecycle.Submit, operation, rowVersion: staleVersion);

        second.Succeeded.ShouldBeFalse();
        second.Code.ShouldBe(ErrorCodes.Request.ConcurrencyConflict);
        second.Category.ShouldBe(ErrorCategory.Conflict);
        StatusOf(operation).ShouldBe(AssetOperationStatus.Submitted);
    }

    // ── FR-013a: the return rules ───────────────────────────────────────────

    [TestCase("")]
    [TestCase("   ")]
    public async Task Return_WithoutAReason_IsRejected(string reason)
    {
        var operation = _data.Operation(status: AssetOperationStatus.Submitted);

        var result = await RunAsync(Lifecycle.Return, operation, ReviewerId, reason: reason);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.CorrectionReasonRequired);
        StatusOf(operation).ShouldBe(AssetOperationStatus.Submitted);
        _data.Table<ApprovalHistory>().ShouldBeEmpty();
    }

    [Test]
    public async Task Return_ByAnUnauthorisedUser_IsRejected()
    {
        var operation = _data.Operation(status: AssetOperationStatus.Submitted);
        _data.Deny(PermissionCodes.AssetReceiptsReturnForCorrection);

        var result = await RunAsync(Lifecycle.Return, operation, ReviewerId, reason: "سبب الإعادة");

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Request.Forbidden);
        result.Category.ShouldBe(ErrorCategory.Authorization);
        StatusOf(operation).ShouldBe(AssetOperationStatus.Submitted);
        _data.Table<ApprovalHistory>().ShouldBeEmpty();
    }

    [Test]
    public async Task Return_RacingAnApproval_WhenTheApprovalCommitsFirst_Loses()
    {
        var operation = _data.Operation(status: AssetOperationStatus.Submitted, createdBy: PreparerId.ToString());
        var staleVersion = (byte[])operation.RowVersion.Clone();

        var approval = await RunAsync(Lifecycle.Approve, operation, ApproverId, rowVersion: staleVersion);
        approval.Succeeded.ShouldBeTrue();

        var returned = await RunAsync(Lifecycle.Return, operation, ReviewerId, reason: "أثناء الاعتماد", rowVersion: staleVersion);

        returned.Succeeded.ShouldBeFalse();
        returned.Code.ShouldBe(ErrorCodes.Request.ConcurrencyConflict);
        returned.Category.ShouldBe(ErrorCategory.Conflict);
        StatusOf(operation).ShouldBe(AssetOperationStatus.Approved);
        _data.Table<ApprovalHistory>().ShouldBeEmpty();
    }

    [Test]
    public async Task Return_RacingAnApproval_WhenTheReturnCommitsFirst_Loses()
    {
        var operation = _data.Operation(status: AssetOperationStatus.Submitted);
        var staleVersion = (byte[])operation.RowVersion.Clone();

        var returned = await RunAsync(Lifecycle.Return, operation, ReviewerId, reason: "ناقص مستند", rowVersion: staleVersion);
        returned.Succeeded.ShouldBeTrue();

        var approval = await RunAsync(Lifecycle.Approve, operation, ApproverId, rowVersion: staleVersion);

        approval.Succeeded.ShouldBeFalse();
        approval.Code.ShouldBe(ErrorCodes.Request.ConcurrencyConflict);
        approval.Category.ShouldBe(ErrorCategory.Conflict);
        StatusOf(operation).ShouldBe(AssetOperationStatus.Draft);
        _data.Table<ApprovalHistory>().ShouldHaveSingleItem()
            .Action.ShouldBe(ApprovalAction.Return);
    }

    // ── The real validators, which run in the pipeline before the handler ───

    [Test]
    public void ReturnValidator_RejectsAMissingOrOversizedReason()
    {
        var validator = new ReturnOperationForCorrectionCommandValidator();

        validator.Validate(new ReturnOperationForCorrectionCommand(1, [1], string.Empty)).IsValid.ShouldBeFalse();
        validator.Validate(new ReturnOperationForCorrectionCommand(1, [1], new string('س', 1001))).IsValid.ShouldBeFalse();
        validator.Validate(new ReturnOperationForCorrectionCommand(1, [], "سبب")).IsValid.ShouldBeFalse();
        validator.Validate(new ReturnOperationForCorrectionCommand(1, [1], "سبب")).IsValid.ShouldBeTrue();
    }

    [Test]
    public void CancelValidator_RejectsAMissingOrOversizedReason()
    {
        var validator = new CancelOperationCommandValidator();

        validator.Validate(new CancelOperationCommand(1, [1], string.Empty)).IsValid.ShouldBeFalse();
        validator.Validate(new CancelOperationCommand(1, [1], new string('س', 1001))).IsValid.ShouldBeFalse();
        validator.Validate(new CancelOperationCommand(1, [1], "سبب")).IsValid.ShouldBeTrue();
    }

    [Test]
    public void SubmitAndExecuteValidators_RequireAnIdAndARowVersion()
    {
        new SubmitOperationCommandValidator().Validate(new SubmitOperationCommand(0, [])).IsValid.ShouldBeFalse();
        new SubmitOperationCommandValidator().Validate(new SubmitOperationCommand(1, [1])).IsValid.ShouldBeTrue();

        new ExecuteOperationCommandValidator().Validate(new ExecuteOperationCommand(0, [])).IsValid.ShouldBeFalse();
        new ExecuteOperationCommandValidator().Validate(new ExecuteOperationCommand(1, [1])).IsValid.ShouldBeTrue();
    }

    // ── Helpers ─────────────────────────────────────────────────────────────

    private Task<Result> RunAsync(
        Lifecycle lifecycle,
        AssetOperation operation,
        int userId = ApproverId,
        string? reason = null,
        byte[]? rowVersion = null)
    {
        var version = rowVersion ?? (byte[])operation.RowVersion.Clone();
        var user = AssetOperationTestData.User(userId);
        var ct = CancellationToken.None;

        return lifecycle switch
        {
            Lifecycle.Submit => new SubmitOperationCommandHandler(_data.Context, _data.Identity.Object, user)
                .Handle(new SubmitOperationCommand(operation.Id, version), ct),

            Lifecycle.Approve => new ApproveOperationCommandHandler(_data.Context, _data.Identity.Object, user)
                .Handle(new ApproveOperationCommand(operation.Id, version, Comments: null), ct),

            Lifecycle.Return => new ReturnOperationForCorrectionCommandHandler(
                    _data.Context, _data.Identity.Object, user, new ApprovalService(_data.Context))
                .Handle(new ReturnOperationForCorrectionCommand(operation.Id, version, reason ?? "سبب الإعادة"), ct),

            Lifecycle.Cancel => new CancelOperationCommandHandler(_data.Context, _data.Identity.Object, user)
                .Handle(new CancelOperationCommand(operation.Id, version, reason ?? "سبب الإلغاء"), ct),

            Lifecycle.Execute => new ExecuteOperationCommandHandler(_data.Context, _data.Identity.Object, user)
                .Handle(new ExecuteOperationCommand(operation.Id, version), ct),

            _ => throw new ArgumentOutOfRangeException(nameof(lifecycle), lifecycle, null)
        };
    }

    /// <summary>Reads the status back from the store rather than from the tracked instance.</summary>
    private AssetOperationStatus StatusOf(AssetOperation operation) =>
        _data.Context.AssetOperations.AsNoTracking()
            .Single(o => o.Id == operation.Id)
            .Status;
}
