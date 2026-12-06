using ERP_Government.Application.Assets.Counts.Commands.CompleteCount;
using ERP_Government.Application.Assets.Counts.Commands.RecordCountLine;
using ERP_Government.Application.Assets.Counts.Commands.ReviewCount;
using ERP_Government.Application.Assets.Counts.Commands.StartCount;
using ERP_Government.Application.Assets.Operations.Commands.ApproveOperation;
using ERP_Government.Application.Assets.Operations.Commands.SubmitOperation;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;

namespace ERP_Government.Application.FunctionalTests.Assets.Counts;

/// <summary>
/// T137 / FR-039e, FR-039f, FR-084a: the review is a use case that must precede
/// completion, completion is the only freezing state change, and a frozen count
/// refuses every further change — review, completion again, or a new line.
/// </summary>
[TestFixture]
public class CountReviewOrderingTests : TestBase
{
    private const string PreparerLogin = "assets.cntorder.preparer@local";
    private const string ApproverLogin = "assets.cntorder.approver@local";
    private const string ReviewerLogin = "assets.cntorder.reviewer@local";
    private const string ExecutorLogin = "assets.cntorder.executor@local";

    private static readonly DateOnly OperationDate = new(2025, 1, 25);

    private int _systemLocationId;
    private int _assetGroupId;
    private int _assetOneId;
    private int _assetTwoId;

    [SetUp]
    public override async Task SetUp()
    {
        await base.SetUp();
        AssetTestFixtures.ResetPreparedUsers();

        await AssetTestFixtures.EnsureAssetOperationSequenceAsync();
        await AssetTestFixtures.EnsureAssetSequenceAsync();

        _systemLocationId = await AssetTestFixtures.CreateLocationAsync("LOC-CRD-01");
        _assetGroupId = await AssetTestFixtures.CreateAssetGroupAsync("GRP-CRD");

        _assetOneId = await AddAssetAsync("AST-CRD-001");
        _assetTwoId = await AddAssetAsync("AST-CRD-002");
    }

    [Test]
    public async Task Completing_an_unreviewed_count_is_refused_then_the_reviewed_count_completes()
    {
        await RunAsUserAsync(PreparerLogin,
            PermissionCodes.AssetCountsPrepare,
            PermissionCodes.AssetCountsSubmit);
        var countOperationId = await StartAndCountOneAsync();

        var submitted = await SubmitAndApproveAsync(countOperationId);
        submitted.Succeeded.ShouldBeTrue($"{submitted.Code}: {string.Join(", ", submitted.Errors)}");

        // FR-039f: completion refuses an unreviewed count without moving it.
        await RunAsUserAsync(ExecutorLogin, PermissionCodes.AssetCountsExecute);
        var refused = await CompleteAsync(countOperationId);
        refused.Succeeded.ShouldBeFalse();
        refused.Code.ShouldBe(ErrorCodes.Assets.CountReviewRequired);

        var stillApproved = await TestApp.FindAsync<AssetOperation>(countOperationId);
        stillApproved.ShouldNotBeNull();
        stillApproved!.Status.ShouldBe(AssetOperationStatus.Approved);

        // FR-084a: the review is documented while the count stays Approved.
        await RunAsUserAsync(ReviewerLogin, PermissionCodes.AssetCountsReview);
        var reviewed = await ReviewAsync(countOperationId);
        reviewed.Succeeded.ShouldBeTrue($"{reviewed.Code}: {string.Join(", ", reviewed.Errors)}");

        var count = await TestApp.FindAsync<AssetCount>(countOperationId);
        count.ShouldNotBeNull();
        count!.ReviewedById.ShouldNotBeNull();
        count.ReviewedAt.ShouldNotBeNull();

        var operation = await TestApp.FindAsync<AssetOperation>(countOperationId);
        operation.ShouldNotBeNull();
        operation!.Status.ShouldBe(AssetOperationStatus.Approved);

        // Then completion freezes the document.
        await RunAsUserAsync(ExecutorLogin, PermissionCodes.AssetCountsExecute);
        var completed = await CompleteAsync(countOperationId);
        completed.Succeeded.ShouldBeTrue($"{completed.Code}: {string.Join(", ", completed.Errors)}");

        operation = await TestApp.FindAsync<AssetOperation>(countOperationId);
        operation.ShouldNotBeNull();
        operation!.Status.ShouldBe(AssetOperationStatus.Completed);

        count = await TestApp.FindAsync<AssetCount>(countOperationId);
        count.ShouldNotBeNull();
        count!.CompletedAt.ShouldNotBeNull();

        // The line rows survived the freeze exactly as recorded.
        var lines = await TestApp.WhereAsync<AssetCountLine>(
            l => l.AssetOperationId == countOperationId);
        lines.Count.ShouldBe(1);
        lines[0].AssetId.ShouldBe(_assetOneId);
    }

    [Test]
    public async Task A_completed_count_refuses_every_further_change()
    {
        await RunAsUserAsync(PreparerLogin,
            PermissionCodes.AssetCountsPrepare,
            PermissionCodes.AssetCountsSubmit);
        var countOperationId = await StartAndCountOneAsync();

        var submitted = await SubmitAndApproveAsync(countOperationId);
        submitted.Succeeded.ShouldBeTrue($"{submitted.Code}: {string.Join(", ", submitted.Errors)}");

        await RunAsUserAsync(ReviewerLogin, PermissionCodes.AssetCountsReview);
        var reviewed = await ReviewAsync(countOperationId);
        reviewed.Succeeded.ShouldBeTrue($"{reviewed.Code}: {string.Join(", ", reviewed.Errors)}");

        await RunAsUserAsync(ExecutorLogin, PermissionCodes.AssetCountsExecute);
        var completed = await CompleteAsync(countOperationId);
        completed.Succeeded.ShouldBeTrue($"{completed.Code}: {string.Join(", ", completed.Errors)}");

        // FR-039e: the frozen count refuses an observation, a review, and a completion
        // again — each as a coded refusal, none of them a state change.
        await RunAsUserAsync(PreparerLogin, PermissionCodes.AssetCountsPrepare);
        var lateObservation = await RecordAsync(countOperationId, _assetTwoId);
        lateObservation.Succeeded.ShouldBeFalse();
        lateObservation.Code.ShouldBe(ErrorCodes.Assets.CountAlreadyCompleted);

        await RunAsUserAsync(ReviewerLogin, PermissionCodes.AssetCountsReview);
        var lateReview = await ReviewAsync(countOperationId);
        lateReview.Succeeded.ShouldBeFalse();
        lateReview.Code.ShouldBe(ErrorCodes.Assets.CountAlreadyCompleted);

        await RunAsUserAsync(ExecutorLogin, PermissionCodes.AssetCountsExecute);
        var lateCompletion = await CompleteAsync(countOperationId);
        lateCompletion.Succeeded.ShouldBeFalse();
        lateCompletion.Code.ShouldBe(ErrorCodes.Assets.CountAlreadyCompleted);

        var lines = await TestApp.WhereAsync<AssetCountLine>(
            l => l.AssetOperationId == countOperationId);
        lines.Count.ShouldBe(1, "لا يُضاف سطر بعد الإكمال");
    }

    [Test]
    public async Task A_reviewed_count_refuses_a_second_review()
    {
        await RunAsUserAsync(PreparerLogin,
            PermissionCodes.AssetCountsPrepare,
            PermissionCodes.AssetCountsSubmit);
        var countOperationId = await StartAndCountOneAsync();

        var submitted = await SubmitAndApproveAsync(countOperationId);
        submitted.Succeeded.ShouldBeTrue($"{submitted.Code}: {string.Join(", ", submitted.Errors)}");

        await RunAsUserAsync(ReviewerLogin, PermissionCodes.AssetCountsReview);
        var reviewed = await ReviewAsync(countOperationId);
        reviewed.Succeeded.ShouldBeTrue($"{reviewed.Code}: {string.Join(", ", reviewed.Errors)}");

        var again = await ReviewAsync(countOperationId);
        again.Succeeded.ShouldBeFalse();
        again.Code.ShouldBe(ErrorCodes.Assets.CountAlreadyReviewed);

        var count = await TestApp.FindAsync<AssetCount>(countOperationId);
        count.ShouldNotBeNull();
        count!.ReviewedAt.ShouldNotBeNull();
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private async Task<int> StartAndCountOneAsync()
    {
        var started = await TestApp.SendAsync(new StartCountCommand(
            OperationDate: OperationDate,
            CountType: AssetCountType.Comprehensive));
        started.Succeeded.ShouldBeTrue($"{started.Code}: {string.Join(", ", started.Errors)}");
        var countOperationId = started.Value!;

        await RecordAsync(countOperationId, _assetOneId);
        return countOperationId;
    }

    private async Task<Result> RecordAsync(int countOperationId, int assetId) =>
        await TestApp.SendAsync(new RecordCountLineCommand(
            AssetOperationId: countOperationId,
            AssetId: assetId,
            UnregisteredDescription: null,
            ObservedSerialNumber: null,
            PhysicalLocationId: _systemLocationId,
            PhysicalEmployeeId: null,
            PhysicalDepartmentId: null,
            PhysicalCondition: AssetCondition.Serviceable,
            FoundState: AssetCountFoundState.Found,
            DiscrepancyNotes: null));

    private static async Task<Result> SubmitAndApproveAsync(int operationId)
    {
        var operation = await TestApp.FindAsync<AssetOperation>(operationId);
        operation.ShouldNotBeNull();
        var submit = await TestApp.SendAsync(new SubmitOperationCommand(operationId, operation!.RowVersion));
        if (!submit.Succeeded)
            return submit;

        await RunAsUserAsync(ApproverLogin, PermissionCodes.AssetCountsApprove);
        operation = await TestApp.FindAsync<AssetOperation>(operationId);
        operation.ShouldNotBeNull();
        return await TestApp.SendAsync(new ApproveOperationCommand(
            operationId, operation!.RowVersion, Comments: "معتمد"));
    }

    private static async Task<Result> ReviewAsync(int operationId) =>
        await TestApp.SendAsync(new ReviewCountCommand(
            AssetOperationId: operationId,
            RowVersion: (await TestApp.FindAsync<AssetOperation>(operationId))!.RowVersion));

    private static async Task<Result> CompleteAsync(int operationId) =>
        await TestApp.SendAsync(new CompleteCountCommand(
            AssetOperationId: operationId,
            RowVersion: (await TestApp.FindAsync<AssetOperation>(operationId))!.RowVersion));

    private static Task RunAsUserAsync(string login, params string[] permissions) =>
        AssetTestFixtures.RunAsUserWithPermissionsAsync(login, permissions);

    private async Task<int> AddAssetAsync(string code)
    {
        var asset = new Asset
        {
            Code = code,
            Name = $"أصل {code}",
            AssetGroupId = _assetGroupId,
            Status = AssetAssetStatus.Active,
            IsActive = true,
            LocationId = _systemLocationId,
            Condition = AssetCondition.Serviceable
        };
        await TestApp.AddAsync(asset);
        return asset.Id;
    }
}
