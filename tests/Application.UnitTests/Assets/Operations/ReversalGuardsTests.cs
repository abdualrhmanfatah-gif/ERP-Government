using ERP_Government.Application.Assets.Operations.Commands.ReverseOperation;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Models;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets.Operations;

/// <summary>
/// FR-101, FR-102: the date guards around a reversal — a closed fiscal period refuses
/// it, a live later effect refuses it, and neither a cancelled document, a later count,
/// nor a different asset blocks it.
/// </summary>
[TestFixture]
public class ReversalGuardsTests
{
    private const int UserId = 7;

    private AssetOperationTestData _data = null!;

    [SetUp]
    public void SetUp() => _data = new AssetOperationTestData();

    [TearDown]
    public void TearDown() => _data.Dispose();

    private async Task<Result<int>> ReverseAsync(
        AssetOperation operation, string reason = "خطأ في بيانات العكس") =>
        await new ReverseOperationCommandHandler(
                _data.Context, _data.Identity.Object,
                AssetOperationTestData.User(UserId), _data.Sequence.Object)
            .Handle(new ReverseOperationCommand(
                    operation.Id, operation.RowVersion,
                    AssetOperationTestData.ReversalDate, reason),
                CancellationToken.None);

    [Test]
    public async Task Reverse_InsideALockedFiscalPeriod_IsRefused()
    {
        var original = _data.Operation(
            type: AssetOperationType.Receipt, status: AssetOperationStatus.Completed);
        _data.FiscalPeriod.IsLockedForPosting = true;
        _data.Context.SaveChanges();

        var result = await ReverseAsync(original);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Accounting.PeriodClosed,
            "الفترة التي تُقفل العكس هي فترة تاريخ سريانه، لا فترة الأصل الأصلي");
        _data.Table<AssetOperation>()
            .Count(o => o.ReversalOfOperationId != null)
            .ShouldBe(0);
    }

    [Test]
    public async Task Reverse_AnOriginalFromALaterClosedPeriod_SucceedsInsideAnOpenJanuary()
    {
        // R13: a March original reversed in January is dated January and refused by
        // neither March's state nor the original's period binding.
        var original = _data.Operation(
            type: AssetOperationType.Receipt, status: AssetOperationStatus.Completed);

        var result = await ReverseAsync(original);

        result.Succeeded.ShouldBeTrue();
    }

    [Test]
    public async Task Reverse_IsNotBlockedByACancelledLaterOperation()
    {
        var original = _data.Operation(
            type: AssetOperationType.Receipt, status: AssetOperationStatus.Completed);
        _data.LineFor(original, _data.Asset);

        var cancelled = _data.Operation(
            type: AssetOperationType.Receipt, status: AssetOperationStatus.Cancelled);
        cancelled.OperationDate = original.OperationDate.AddDays(5);
        _data.Context.SaveChanges();
        _data.LineFor(cancelled, _data.Asset);

        var result = await ReverseAsync(original);

        result.Succeeded.ShouldBeTrue();
    }

    [Test]
    public async Task Reverse_IsNotBlockedByALaterCountOnTheSameAsset()
    {
        var original = _data.Operation(
            type: AssetOperationType.Receipt, status: AssetOperationStatus.Completed);
        _data.LineFor(original, _data.Asset);

        // FR-090: a count observes; it changes no value, so it cannot contradict the
        // reversal of a value-changing operation.
        var count = _data.Operation(
            type: AssetOperationType.Count, status: AssetOperationStatus.Completed);
        count.OperationDate = original.OperationDate.AddDays(5);
        _data.Context.SaveChanges();
        var countLine = new AssetCountLine
        {
            AssetOperationId = count.Id,
            LineNumber = 1,
            AssetId = _data.Asset.Id,
            FoundState = AssetCountFoundState.Found,
            CountedAt = DateTimeOffset.UtcNow
        };
        _data.Seed(countLine);

        var result = await ReverseAsync(original);

        result.Succeeded.ShouldBeTrue();
    }

    [Test]
    public async Task Reverse_IsNotBlockedByALaterOperationOnADifferentAsset()
    {
        var original = _data.Operation(
            type: AssetOperationType.Receipt, status: AssetOperationStatus.Completed);
        _data.LineFor(original, _data.Asset);

        var otherAsset = new Asset
        {
            Code = "AST-OTHER-1",
            Name = "أصل آخر",
            AssetGroup = _data.Group
        };
        _data.Seed(otherAsset);

        var later = _data.Operation(
            type: AssetOperationType.Receipt, status: AssetOperationStatus.Completed);
        later.OperationDate = original.OperationDate.AddDays(5);
        _data.Context.SaveChanges();
        _data.LineFor(later, otherAsset);

        var result = await ReverseAsync(original);

        result.Succeeded.ShouldBeTrue();
    }
}
