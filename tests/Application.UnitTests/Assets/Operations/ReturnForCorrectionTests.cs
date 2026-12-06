using ERP_Government.Application.Assets.Operations.Commands.ApproveOperation;
using ERP_Government.Application.Assets.Operations.Commands.ReturnOperationForCorrection;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Application.Security.Common;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Security.Entities;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets.Operations;

/// <summary>
/// FR-013a: the single permitted backward edge, <c>Submitted → Draft</c> — the path
/// itself, its mandatory reason, its authorisation gate, and the concurrency guard that
/// keeps a return and an approval from both committing on the same operation.
/// </summary>
/// <remarks>
/// The handler records its decision through the real <see cref="ApprovalService"/>, so
/// every case that reaches the recording step needs a <see cref="User"/> row for the
/// decider — the service fails closed without one.
/// </remarks>
[TestFixture]
public class ReturnForCorrectionTests
{
    private const int PreparerId = 10;
    private const int ReviewerId = 30;

    private AssetOperationTestData _data = null!;

    [SetUp]
    public void SetUp() => _data = new AssetOperationTestData();

    [TearDown]
    public void TearDown() => _data.Dispose();

    [Test]
    public async Task Return_FromSubmitted_MovesTheOperationBackToDraft()
    {
        var operation = _data.Operation(
            status: AssetOperationStatus.Submitted, createdBy: PreparerId.ToString());
        EnsureUser(ReviewerId);
        var version = (byte[])operation.RowVersion.Clone();

        var result = await ReturnAsync(operation, ReviewerId, "  ناقص مستند الصرف  ", version);

        result.Succeeded.ShouldBeTrue();
        StatusOf(operation).ShouldBe(AssetOperationStatus.Draft);
        ReasonOf(operation).ShouldBe("ناقص مستند الصرف");

        // The identity of the document survives the round trip: same row, same number
        // (FR-013b — it stays editable and re-submittable under its own identifier).
        SameRow(operation).ShouldBeTrue();
    }

    [TestCase("")]
    [TestCase("   ")]
    public async Task Return_WithoutAReason_IsRefusedAndChangesNothing(string reason)
    {
        var operation = _data.Operation(status: AssetOperationStatus.Submitted);
        EnsureUser(ReviewerId);

        var result = await ReturnAsync(operation, ReviewerId, reason);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.CorrectionReasonRequired);
        result.Category.ShouldBe(ErrorCategory.Validation);
        StatusOf(operation).ShouldBe(AssetOperationStatus.Submitted);
        _data.Table<ApprovalHistory>().ShouldBeEmpty();
    }

    [Test]
    public async Task Return_ByAnUnauthorisedReviewer_IsRefusedAndChangesNothing()
    {
        var operation = _data.Operation(status: AssetOperationStatus.Submitted);
        EnsureUser(ReviewerId);
        _data.Deny(PermissionCodes.AssetReceiptsReturnForCorrection);

        var result = await ReturnAsync(operation, ReviewerId, "سبب الإعادة");

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Request.Forbidden);
        result.Category.ShouldBe(ErrorCategory.Authorization);
        _data.AuthorizationRequests.ShouldContain(
            (ReviewerId, PermissionCodes.AssetReceiptsReturnForCorrection));
        StatusOf(operation).ShouldBe(AssetOperationStatus.Submitted);
        _data.Table<ApprovalHistory>().ShouldBeEmpty();
    }

    [TestCase(AssetOperationStatus.Draft)]
    [TestCase(AssetOperationStatus.Approved)]
    [TestCase(AssetOperationStatus.Completed)]
    [TestCase(AssetOperationStatus.Cancelled)]
    [TestCase(AssetOperationStatus.Reversed)]
    public async Task Return_OutsideSubmitted_IsRefused(AssetOperationStatus status)
    {
        var operation = _data.Operation(status: status);
        EnsureUser(ReviewerId);

        var result = await ReturnAsync(operation, ReviewerId, "سبب الإعادة");

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.OperationNotSubmittable);
        StatusOf(operation).ShouldBe(status);
        _data.Table<ApprovalHistory>().ShouldBeEmpty();
    }

    [Test]
    public async Task Return_RacingAnApproval_WhenTheApprovalCommitsFirst_Loses()
    {
        var operation = _data.Operation(
            status: AssetOperationStatus.Submitted, createdBy: PreparerId.ToString());
        EnsureUser(ReviewerId);
        var staleVersion = (byte[])operation.RowVersion.Clone();

        var approveHandler = new ApproveOperationCommandHandler(
            _data.Context, _data.Identity.Object, AssetOperationTestData.User(ReviewerId + 10));
        var approved = await approveHandler.Handle(
            new ApproveOperationCommand(operation.Id, staleVersion, Comments: null),
            CancellationToken.None);
        approved.Succeeded.ShouldBeTrue();

        var result = await ReturnAsync(
            operation, ReviewerId, "أثناء الاعتماد", staleVersion);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Request.ConcurrencyConflict);
        result.Category.ShouldBe(ErrorCategory.Conflict);
        StatusOf(operation).ShouldBe(AssetOperationStatus.Approved);
        _data.Table<ApprovalHistory>().ShouldBeEmpty();
    }

    [Test]
    public async Task Return_RacingAnApproval_WhenTheReturnCommitsFirst_Loses()
    {
        var operation = _data.Operation(status: AssetOperationStatus.Submitted);
        EnsureUser(ReviewerId);
        var staleVersion = (byte[])operation.RowVersion.Clone();

        var returned = await ReturnAsync(operation, ReviewerId, "ناقص مستند", staleVersion);
        returned.Succeeded.ShouldBeTrue();

        var approveHandler = new ApproveOperationCommandHandler(
            _data.Context, _data.Identity.Object, AssetOperationTestData.User(ReviewerId + 10));
        var result = await approveHandler.Handle(
            new ApproveOperationCommand(operation.Id, staleVersion, Comments: null),
            CancellationToken.None);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Request.ConcurrencyConflict);
        result.Category.ShouldBe(ErrorCategory.Conflict);
        StatusOf(operation).ShouldBe(AssetOperationStatus.Draft);
    }

    [Test]
    public async Task Return_WithoutAnIdentityRecord_FailsClosedWithoutHalfWriting()
    {
        // The decider has no row in the user table: recording must fail rather than
        // write a decision whose author cannot be resolved, and the status change must
        // not be left pending behind the failure.
        var operation = _data.Operation(status: AssetOperationStatus.Submitted);

        var result = await ReturnAsync(operation, ReviewerId, "سبب الإعادة");

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Request.InternalError);
        result.Category.ShouldBe(ErrorCategory.Internal);
        StatusOf(operation).ShouldBe(AssetOperationStatus.Submitted);
        _data.Table<ApprovalHistory>().ShouldBeEmpty();
    }

    // ── Helpers ─────────────────────────────────────────────────────────────

    private Task<Result> ReturnAsync(
        AssetOperation operation, int userId, string reason, byte[]? rowVersion = null)
    {
        var handler = new ReturnOperationForCorrectionCommandHandler(
            _data.Context,
            _data.Identity.Object,
            AssetOperationTestData.User(userId),
            new ApprovalService(_data.Context));

        return handler.Handle(
            new ReturnOperationForCorrectionCommand(
                operation.Id, rowVersion ?? (byte[])operation.RowVersion.Clone(), reason),
            CancellationToken.None);
    }

    /// <summary>Gives the decider the row <c>IApprovalService</c> resolves them through.</summary>
    private void EnsureUser(params int[] ids)
    {
        foreach (var id in ids)
        {
            if (_data.Context.Users.Find(id) is null)
            {
                _data.Context.Users.Add(new User
                {
                    Id = id,
                    Login = $"asset.return.{id}",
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

    private string? ReasonOf(AssetOperation operation) =>
        _data.Context.AssetOperations.AsNoTracking()
            .Single(o => o.Id == operation.Id)
            .Reason;

    private bool SameRow(AssetOperation operation) =>
        _data.Context.AssetOperations.AsNoTracking()
            .Any(o => o.Id == operation.Id
                && o.OperationNumber == operation.OperationNumber);
}
