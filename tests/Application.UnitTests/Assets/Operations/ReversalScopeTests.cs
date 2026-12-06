using ERP_Government.Application.Assets.Operations.Commands.ReverseOperation;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Models;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets.Operations;

/// <summary>
/// FR-022a: the boundary of a reversal is the original operation, not the asset — two
/// different operations on one asset each carry their own reversal, and reversing one
/// never touches the other.
/// </summary>
[TestFixture]
public class ReversalScopeTests
{
    private const int UserId = 7;

    private AssetOperationTestData _data = null!;

    [SetUp]
    public void SetUp() => _data = new AssetOperationTestData();

    [TearDown]
    public void TearDown() => _data.Dispose();

    private async Task<Result<int>> ReverseAsync(
        AssetOperation operation, string reason = "تصحيح جزئي") =>
        await new ReverseOperationCommandHandler(
                _data.Context, _data.Identity.Object,
                AssetOperationTestData.User(UserId), _data.Sequence.Object)
            .Handle(new ReverseOperationCommand(
                    operation.Id, operation.RowVersion,
                    AssetOperationTestData.ReversalDate, reason),
                CancellationToken.None);

    [Test]
    public async Task TwoOperationsOnTheSameAsset_EachReverseIndependently()
    {
        var first = _data.Operation(
            type: AssetOperationType.Receipt, status: AssetOperationStatus.Completed);
        _data.LineFor(first, _data.Asset);
        var second = _data.Operation(
            type: AssetOperationType.Receipt, status: AssetOperationStatus.Completed);
        _data.LineFor(second, _data.Asset);

        (await ReverseAsync(first)).Succeeded.ShouldBeTrue();

        // The boundary: the sibling operation on the same asset is untouched.
        second.Status.ShouldBe(AssetOperationStatus.Completed);

        (await ReverseAsync(second)).Succeeded.ShouldBeTrue();

        var reversals = _data.Table<AssetOperation>()
            .Where(o => o.ReversalOfOperationId != null)
            .ToList();
        reversals.Count.ShouldBe(2);
        reversals.Select(o => o.ReversalOfOperationId!.Value)
            .ShouldBe([first.Id, second.Id], ignoreOrder: true);
        first.Status.ShouldBe(AssetOperationStatus.Reversed);
        second.Status.ShouldBe(AssetOperationStatus.Reversed);
    }

    [Test]
    public async Task ReversingTheLaterOperation_UnblocksTheEarlierOne()
    {
        var earlier = _data.Operation(
            type: AssetOperationType.Receipt, status: AssetOperationStatus.Completed);
        _data.LineFor(earlier, _data.Asset);

        var later = _data.Operation(
            type: AssetOperationType.Receipt, status: AssetOperationStatus.Completed);
        later.OperationDate = earlier.OperationDate.AddDays(10);
        _data.Context.SaveChanges();
        _data.LineFor(later, _data.Asset);

        // FR-102: the live later effect contradicts the backdated reversal.
        var refused = await ReverseAsync(earlier);
        refused.Succeeded.ShouldBeFalse();
        refused.Code.ShouldBe(ErrorCodes.Assets.ReversalNotAllowed);

        // Reversing the later operation first resolves its effect; only then does the
        // earlier one become reversible — the guard reads live effects, not history.
        (await ReverseAsync(later)).Succeeded.ShouldBeTrue();
        later.Status.ShouldBe(AssetOperationStatus.Reversed);

        (await ReverseAsync(earlier)).Succeeded.ShouldBeTrue();
        earlier.Status.ShouldBe(AssetOperationStatus.Reversed);
    }
}
