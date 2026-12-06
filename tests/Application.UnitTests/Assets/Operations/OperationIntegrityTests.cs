using ERP_Government.Application.Assets.Operations.Commands.SubmitOperation;
using ERP_Government.Application.Assets.Operations.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Models;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets.Operations;

/// <summary>
/// FR-019 (source/reversal self-links and cycles) and FR-022 (the same asset once
/// inside one ordinary operation), through the two guards that carry those rules and
/// through the submit gate that enforces the graph rule server-side (FR-108).
/// </summary>
[TestFixture]
public class OperationIntegrityTests
{
    private AssetOperationTestData _data = null!;

    [SetUp]
    public void SetUp() => _data = new AssetOperationTestData();

    [TearDown]
    public void TearDown() => _data.Dispose();

    // ── FR-019: self-links ──────────────────────────────────────────────────

    [Test]
    public async Task SelfLink_AsItsOwnSource_IsRefused()
    {
        var operation = _data.Operation(type: AssetOperationType.Transfer);

        var result = await ValidateAsync(operation.Id, operation.Id, null);

        result.ShouldNotBeNull();
        result!.Code.ShouldBe(ErrorCodes.Assets.OperationSelfReference);
        result.Category.ShouldBe(ErrorCategory.BusinessRule);
        result.Message.ShouldNotBeNullOrWhiteSpace();
    }

    [Test]
    public async Task SelfLink_AsItsOwnReversal_IsRefused()
    {
        var operation = _data.Operation(type: AssetOperationType.Transfer);

        var result = await ValidateAsync(operation.Id, null, operation.Id);

        result.ShouldNotBeNull();
        result!.Code.ShouldBe(ErrorCodes.Assets.OperationSelfReference);
        result.Category.ShouldBe(ErrorCategory.BusinessRule);
    }

    // ── FR-019: cycles ──────────────────────────────────────────────────────

    [Test]
    public async Task ALinkBackToTheSameOperationThroughAnotherRow_IsRefused()
    {
        var operation = _data.Operation(type: AssetOperationType.Transfer);
        var other = _data.Operation(type: AssetOperationType.Transfer);
        Link(operation, source: other.Id);
        Link(other, source: operation.Id);

        var result = await ValidateAsync(operation.Id, other.Id, null);

        result.ShouldNotBeNull();
        result!.Code.ShouldBe(ErrorCodes.Assets.OperationCycleDetected);
        result.Category.ShouldBe(ErrorCategory.BusinessRule);
    }

    [Test]
    public async Task ACycleAcrossSeveralOperations_IsRefused()
    {
        var first = _data.Operation(type: AssetOperationType.Transfer);
        var second = _data.Operation(type: AssetOperationType.Transfer);
        var third = _data.Operation(type: AssetOperationType.Transfer);
        Link(second, source: third.Id);
        Link(third, source: first.Id);

        var result = await ValidateAsync(first.Id, second.Id, null);

        result.ShouldNotBeNull();
        result!.Code.ShouldBe(ErrorCodes.Assets.OperationCycleDetected);
    }

    [Test]
    public async Task ACycleReachedThroughTheReversalRelation_IsRefused()
    {
        var original = _data.Operation(type: AssetOperationType.Transfer);
        var later = _data.Operation(type: AssetOperationType.Transfer);
        Link(later, reversalOf: original.Id);

        // Reversing an operation that already reverses this one closes the ring.
        var result = await ValidateAsync(original.Id, null, later.Id);

        result.ShouldNotBeNull();
        result!.Code.ShouldBe(ErrorCodes.Assets.OperationCycleDetected);
    }

    // ── FR-019: what stays allowed ──────────────────────────────────────────

    [Test]
    public async Task AnOperationWithoutAnyLink_IsAllowed()
    {
        var operation = _data.Operation(type: AssetOperationType.Transfer);

        var result = await ValidateAsync(operation.Id, null, null);

        result.ShouldBeNull();
    }

    [Test]
    public async Task SeparateOperationsOfTheSameType_WithoutACycle_AreAllowed()
    {
        // FR-019 explicitly keeps operations of the same type in scope for linking as
        // long as they are separate documents: a chain is not a cycle. The three are
        // all Transfers, and each link points one way only — linking each back at the
        // other would be the two-node ring the rule exists to refuse.
        var operation = _data.Operation(type: AssetOperationType.Transfer);
        var other = _data.Operation(type: AssetOperationType.Transfer);
        var unrelated = _data.Operation(type: AssetOperationType.Transfer);
        Link(other, source: unrelated.Id);

        var result = await ValidateAsync(operation.Id, other.Id, null);

        result.ShouldBeNull();
    }

    [Test]
    public async Task ADeeperChainWithoutACycle_IsAllowed()
    {
        var operation = _data.Operation(type: AssetOperationType.Transfer);
        var parent = _data.Operation(type: AssetOperationType.Transfer);
        var grandParent = _data.Operation(type: AssetOperationType.Transfer);
        Link(parent, source: grandParent.Id);

        var result = await ValidateAsync(operation.Id, parent.Id, null);

        result.ShouldBeNull();
    }

    [Test]
    public async Task Submit_WithASelfSourceLink_IsRefusedBeforeTheOperationMoves()
    {
        // The graph rule is enforced on the server at the gate every operation passes
        // through, so a self-link can never be submitted whatever the client says
        // (FR-108, FR-019).
        var operation = _data.Operation(type: AssetOperationType.Receipt);
        _data.LineFor(operation);
        Link(operation, source: operation.Id);

        var result = await SubmitAsync(operation);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.OperationSelfReference);
        result.Category.ShouldBe(ErrorCategory.BusinessRule);
        StatusOf(operation).ShouldBe(AssetOperationStatus.Draft);
    }

    // ── FR-022: one asset once inside one operation ─────────────────────────

    [Test]
    public void TheSameAssetTwiceInsideOneOperation_IsRefused()
    {
        var operation = _data.Operation(type: AssetOperationType.Revaluation);

        var result = OperationInvariants.EnsureNoDuplicateAsset(operation, [101, 102, 101]);

        result.ShouldNotBeNull();
        result!.Code.ShouldBe(ErrorCodes.Assets.OperationDuplicateAsset);
        result.Category.ShouldBe(ErrorCategory.BusinessRule);
        result.Message.ShouldNotBeNull();
        result.Message!.ShouldContain("101");
    }

    [Test]
    public void DistinctAssetsInsideOneOperation_AreAllowed()
    {
        var operation = _data.Operation(type: AssetOperationType.Revaluation);

        OperationInvariants.EnsureNoDuplicateAsset(operation, [101, 102, 103]).ShouldBeNull();
    }

    [Test]
    public void LinesThatHaveNotBoundAnAssetYet_AreNotMistakenForDuplicates()
    {
        // A receipt line binds its asset only at execution (FR-032), so an operation
        // legitimately holds unbound lines: they cannot be duplicates of anything.
        var operation = _data.Operation(type: AssetOperationType.Receipt);

        OperationInvariants.EnsureNoDuplicateAsset(operation, [null, null, 0, 7]).ShouldBeNull();
        OperationInvariants.EnsureNoDuplicateAsset(operation, [null, 0]).ShouldBeNull();
    }

    [Test]
    public void AnOperationWithNoLinesAtAll_HasNoDuplicate()
    {
        var operation = _data.Operation(type: AssetOperationType.Receipt);

        OperationInvariants.EnsureNoDuplicateAsset(operation, []).ShouldBeNull();
    }

    // ── Helpers ─────────────────────────────────────────────────────────────

    private Task<Result?> ValidateAsync(int operationId, int? sourceOperationId, int? reversalOfOperationId) =>
        OperationGraphValidator.ValidateLinksAsync(
            _data.Context, operationId, sourceOperationId, reversalOfOperationId, CancellationToken.None);

    private Task<Result> SubmitAsync(AssetOperation operation) =>
        new SubmitOperationCommandHandler(_data.Context, _data.Identity.Object, AssetOperationTestData.User(10))
            .Handle(
                new SubmitOperationCommand(operation.Id, (byte[])operation.RowVersion.Clone()),
                CancellationToken.None);

    private void Link(AssetOperation operation, int? source = null, int? reversalOf = null)
    {
        operation.SourceOperationId = source;
        operation.ReversalOfOperationId = reversalOf;
        _data.Context.SaveChanges();
    }

    private AssetOperationStatus StatusOf(AssetOperation operation) =>
        _data.Context.AssetOperations.AsNoTracking()
            .Single(o => o.Id == operation.Id)
            .Status;
}
