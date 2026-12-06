using ERP_Government.Application.Assets.Counts.Commands.CompleteCount;
using ERP_Government.Application.Assets.Counts.Commands.DeleteCountLine;
using ERP_Government.Application.Assets.Counts.Commands.RecordCountLine;
using ERP_Government.Application.Assets.Counts.Commands.ReviewCount;
using ERP_Government.Application.Assets.Counts.Commands.UpdateCountLine;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Models;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets.Counts;

/// <summary>
/// FR-039e, FR-039f, FR-084a: the pinning order is lines → review → completion,
/// completion refuses an unreviewed count, and a completed count is immutable.
/// </summary>
[TestFixture]
public class CountReviewAndFreezeTests
{
    private const int CounterId = 10;
    private const int ReviewerId = 20;

    private AssetOperationTestData _data = null!;

    [SetUp]
    public void SetUp() => _data = new AssetOperationTestData();

    [TearDown]
    public void TearDown() => _data.Dispose();

    private async Task<Result> ReviewAsync(AssetOperation operation) =>
        await new ReviewCountCommandHandler(_data.Context, AssetOperationTestData.User(ReviewerId))
            .Handle(new ReviewCountCommand(operation.Id, operation.RowVersion), CancellationToken.None);

    private async Task<Result> CompleteAsync(AssetOperation operation) =>
        await new CompleteCountCommandHandler(
                _data.Context, _data.Identity.Object, AssetOperationTestData.User(CounterId))
            .Handle(new CompleteCountCommand(operation.Id, operation.RowVersion), CancellationToken.None);

    private async Task<Result> RecordAsync(int operationId, int assetId) =>
        await new RecordCountLineCommandHandler(_data.Context, AssetOperationTestData.User(CounterId))
            .Handle(new RecordCountLineCommand(
                AssetOperationId: operationId,
                AssetId: assetId,
                UnregisteredDescription: null,
                ObservedSerialNumber: null,
                PhysicalLocationId: null,
                PhysicalEmployeeId: null,
                PhysicalDepartmentId: null,
                PhysicalCondition: null,
                FoundState: AssetCountFoundState.Found,
                DiscrepancyNotes: null), CancellationToken.None);

    private AssetCountLine SeedLine(int operationId, int assetId, AssetCountFoundState foundState)
    {
        var line = new AssetCountLine
        {
            AssetOperationId = operationId,
            LineNumber = _data.Table<AssetCountLine>().Count(l => l.AssetOperationId == operationId) + 1,
            AssetId = assetId,
            FoundState = foundState,
            CountedById = CounterId,
            CountedAt = DateTimeOffset.UtcNow
        };

        _data.Seed(line);
        return line;
    }

    [Test]
    public async Task Complete_WithoutARecordedReview_IsRefusedAndTheCountStaysApproved()
    {
        var (operation, count) = _data.SeedCount();
        SeedLine(operation.Id, _data.Asset.Id, AssetCountFoundState.Found);

        var result = await CompleteAsync(operation);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.CountReviewRequired);
        operation.Status.ShouldBe(AssetOperationStatus.Approved);
        operation.ExecutedById.ShouldBeNull();
        count.CompletedAt.ShouldBeNull();
        count.ReviewedAt.ShouldBeNull();
    }

    [Test]
    public async Task Review_ThenComplete_IsAccepted_AndTheReviewPrecedesTheCompletion()
    {
        var (operation, count) = _data.SeedCount();
        SeedLine(operation.Id, _data.Asset.Id, AssetCountFoundState.Found);

        var review = await ReviewAsync(operation);

        review.Succeeded.ShouldBeTrue();
        operation.Status.ShouldBe(AssetOperationStatus.Approved);
        count.ReviewedById.ShouldBe(ReviewerId);
        count.ReviewedAt.HasValue.ShouldBeTrue();
        count.CompletedAt.ShouldBeNull();

        var complete = await CompleteAsync(operation);

        complete.Succeeded.ShouldBeTrue();
        operation.Status.ShouldBe(AssetOperationStatus.Completed);
        operation.ExecutedById.ShouldBe(CounterId);
        operation.ExecutedAt.HasValue.ShouldBeTrue();
        count.CompletedAt.HasValue.ShouldBeTrue();
        count.CompletedAt.Value.ShouldBeGreaterThanOrEqualTo(count.ReviewedAt!.Value);
    }

    [Test]
    public async Task Review_AfterCompletion_IsRefused()
    {
        var (operation, _) = _data.SeedCount();
        SeedLine(operation.Id, _data.Asset.Id, AssetCountFoundState.Found);
        (await ReviewAsync(operation)).Succeeded.ShouldBeTrue();
        (await CompleteAsync(operation)).Succeeded.ShouldBeTrue();

        var repeat = await ReviewAsync(operation);

        repeat.Succeeded.ShouldBeFalse();
        repeat.Code.ShouldBe(ErrorCodes.Assets.CountAlreadyCompleted);
    }

    [Test]
    public async Task Review_Twice_IsRefusedWhileTheCountStaysApproved()
    {
        var (operation, count) = _data.SeedCount();
        SeedLine(operation.Id, _data.Asset.Id, AssetCountFoundState.Found);
        (await ReviewAsync(operation)).Succeeded.ShouldBeTrue();

        var repeat = await ReviewAsync(operation);

        repeat.Succeeded.ShouldBeFalse();
        repeat.Code.ShouldBe(ErrorCodes.Assets.CountAlreadyReviewed);
        operation.Status.ShouldBe(AssetOperationStatus.Approved);
        count.ReviewedById.ShouldBe(ReviewerId);
    }

    [Test]
    public async Task Review_BeforeApproval_IsRefused()
    {
        var (operation, _) = _data.SeedCount(status: AssetOperationStatus.Draft);

        var result = await ReviewAsync(operation);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.OperationNotSubmittable);
        operation.Status.ShouldBe(AssetOperationStatus.Draft);
    }

    [Test]
    public async Task Complete_WithALineStillNotExamined_IsRefused()
    {
        var (operation, count) = _data.SeedCount();
        SeedLine(operation.Id, _data.Asset.Id, AssetCountFoundState.NotExamined);
        (await ReviewAsync(operation)).Succeeded.ShouldBeTrue();

        var result = await CompleteAsync(operation);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.CountHasUncountedLines);
        operation.Status.ShouldBe(AssetOperationStatus.Approved);
        count.CompletedAt.ShouldBeNull();
    }

    [Test]
    public async Task AddingALine_AfterCompletion_IsRefusedAndTheLineCountIsUnchanged()
    {
        var (operation, _) = _data.SeedCount();
        SeedLine(operation.Id, _data.Asset.Id, AssetCountFoundState.Found);
        (await ReviewAsync(operation)).Succeeded.ShouldBeTrue();
        (await CompleteAsync(operation)).Succeeded.ShouldBeTrue();

        var result = await RecordAsync(operation.Id, _data.Asset.Id);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.CountAlreadyCompleted);
        _data.Table<AssetCountLine>().Count(l => l.AssetOperationId == operation.Id).ShouldBe(1);
    }

    [Test]
    public async Task EditingALine_AfterCompletion_IsRefusedAndTheLineIsUnchanged()
    {
        var (operation, _) = _data.SeedCount();
        var line = SeedLine(operation.Id, _data.Asset.Id, AssetCountFoundState.Found);
        (await ReviewAsync(operation)).Succeeded.ShouldBeTrue();
        (await CompleteAsync(operation)).Succeeded.ShouldBeTrue();

        var result = await new UpdateCountLineCommandHandler(
                _data.Context, AssetOperationTestData.User(CounterId))
            .Handle(new UpdateCountLineCommand(
                AssetOperationId: operation.Id,
                LineId: line.Id,
                RowVersion: line.RowVersion,
                UnregisteredDescription: null,
                ObservedSerialNumber: null,
                PhysicalLocationId: null,
                PhysicalEmployeeId: null,
                PhysicalDepartmentId: null,
                PhysicalCondition: null,
                FoundState: AssetCountFoundState.NotFound,
                DiscrepancyNotes: "لم يظهر"), CancellationToken.None);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.CountAlreadyCompleted);
        _data.Table<AssetCountLine>().Single(l => l.Id == line.Id)
            .FoundState.ShouldBe(AssetCountFoundState.Found);
    }

    [Test]
    public async Task DeletingALine_AfterCompletion_IsRefusedAndTheLineCountIsUnchanged()
    {
        var (operation, _) = _data.SeedCount();
        var line = SeedLine(operation.Id, _data.Asset.Id, AssetCountFoundState.Found);
        (await ReviewAsync(operation)).Succeeded.ShouldBeTrue();
        (await CompleteAsync(operation)).Succeeded.ShouldBeTrue();

        var result = await new DeleteCountLineCommandHandler(_data.Context)
            .Handle(new DeleteCountLineCommand(operation.Id, line.Id, line.RowVersion), CancellationToken.None);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.CountAlreadyCompleted);
        _data.Table<AssetCountLine>().Count(l => l.AssetOperationId == operation.Id).ShouldBe(1);
    }

    [Test]
    public async Task Review_IsRefusedForAnUnknownCount()
    {
        var result = await new ReviewCountCommandHandler(_data.Context, AssetOperationTestData.User(ReviewerId))
            .Handle(new ReviewCountCommand(9999, []), CancellationToken.None);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.CountNotFound);
    }
}
