using ERP_Government.Application.Assets.Operations.Common;
using ERP_Government.Application.Assets.Operations.Queries.GetOperationHistory;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Security.Entities;
using ERP_Government.Domain.Security.Enums;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets.Operations;

/// <summary>
/// FR-013b, contracts §2.2: the approval trail is newest decision first, carries the
/// approver's name and the recorded reason, never mixes in another document, and stays
/// hidden from a caller who cannot view the operation's type.
/// </summary>
[TestFixture]
public class OperationHistoryQueryTests
{
    private const int CallerId = 7;
    private const int ApproverId = 33;

    private static readonly DateTimeOffset Early = new(2026, 3, 1, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Middle = new(2026, 3, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Late = new(2026, 3, 1, 10, 0, 0, TimeSpan.Zero);

    private AssetOperationTestData _data = null!;

    [SetUp]
    public void SetUp() => _data = new AssetOperationTestData();

    [TearDown]
    public void TearDown() => _data.Dispose();

    [Test]
    public async Task History_returns_the_decisions_newest_first()
    {
        var operation = _data.Operation(AssetOperationType.Registration);
        SeedDecision(operation.Id, ApprovalAction.Submit, Early);
        SeedDecision(operation.Id, ApprovalAction.Return, Middle);
        SeedDecision(operation.Id, ApprovalAction.Submit, Late);

        var result = await HistoryAsync(operation.Id);

        result.Succeeded.ShouldBeTrue();
        result.Value!.Select(i => i.DecisionAt).ShouldBe([Late, Middle, Early]);
        result.Value![0].Action.ShouldBe(nameof(ApprovalAction.Submit));
    }

    [Test]
    public async Task History_breaks_a_timestamp_tie_by_newest_id()
    {
        var operation = _data.Operation(AssetOperationType.Registration);
        var first = SeedDecision(operation.Id, ApprovalAction.Submit, Middle);
        var second = SeedDecision(operation.Id, ApprovalAction.Return, Middle);

        var result = await HistoryAsync(operation.Id);

        result.Value!.Select(i => i.Id).ShouldBe([second.Id, first.Id]);
    }

    [Test]
    public async Task History_projects_the_approver_name_and_reason()
    {
        var operation = _data.Operation(AssetOperationType.Registration);
        _data.Seed(new User
        {
            Id = ApproverId,
            Login = "approver@local",
            RoleId = 1
        });

        SeedDecision(
            operation.Id,
            ApprovalAction.Return,
            Middle,
            reason: "المرفق ناقص",
            requiredRole: PermissionCodes.AssetRegistrationsReturnForCorrection);

        var result = await HistoryAsync(operation.Id);

        var item = result.Value.ShouldHaveSingleItem();
        item.ApproverUserId.ShouldBe(ApproverId);
        item.ApproverName.ShouldBe("approver@local");
        item.Reason.ShouldBe("المرفق ناقص");
        item.RequiredRole.ShouldBe(PermissionCodes.AssetRegistrationsReturnForCorrection);
        item.EvaluationSnapshot.ShouldBe("{}");
    }

    [Test]
    public async Task History_ignores_another_document_and_another_type()
    {
        var operation = _data.Operation(AssetOperationType.Registration);
        SeedDecision(operation.Id, ApprovalAction.Submit, Early);
        SeedDecision(operation.Id, ApprovalAction.Submit, Middle, documentType: "AssetReceipt");
        SeedDecision(operation.Id + 99, ApprovalAction.Submit, Late);

        var result = await HistoryAsync(operation.Id);

        result.Value.ShouldHaveSingleItem().DecisionAt.ShouldBe(Early);
    }

    [Test]
    public async Task History_is_refused_without_the_types_view_permission()
    {
        var operation = _data.Operation(AssetOperationType.Registration);
        _data.Deny(PermissionCodes.AssetRegistrationsView);

        var result = await HistoryAsync(operation.Id);

        result.Succeeded.ShouldBeFalse();
        result.Category.ShouldBe(ErrorCategory.Authorization);
    }

    [Test]
    public async Task History_of_an_unknown_operation_is_not_found()
    {
        var result = await HistoryAsync(int.MaxValue);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Request.NotFound);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private Task<ERP_Government.Application.Common.Models.Result<IReadOnlyList<OperationHistoryItemResponse>>>
        HistoryAsync(int operationId) =>
        new GetOperationHistoryQueryHandler(
                _data.Context,
                _data.Identity.Object,
                AssetOperationTestData.User(CallerId))
            .Handle(new GetOperationHistoryQuery(operationId), CancellationToken.None);

    private ApprovalHistory SeedDecision(
        int operationId,
        ApprovalAction action,
        DateTimeOffset decisionAt,
        string? reason = null,
        string requiredRole = "",
        string documentType = AssetOperationHistory.DocumentType)
    {
        var history = new ApprovalHistory
        {
            DocumentType = documentType,
            DocumentId = operationId,
            ApprovalStep = 1,
            Action = action,
            ApproverUserId = ApproverId,
            RequiredRole = requiredRole,
            Decision = action.ToString(),
            DecisionAt = decisionAt,
            Reason = reason,
            EvaluationSnapshot = "{}"
        };

        _data.Seed(history);
        return history;
    }
}
