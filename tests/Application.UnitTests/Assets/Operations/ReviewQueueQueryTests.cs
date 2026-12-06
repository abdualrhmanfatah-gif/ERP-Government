using ERP_Government.Application.Assets.Operations.Common;
using ERP_Government.Application.Assets.Operations.Queries.GetReviewQueue;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Organization.Entities;
using ERP_Government.Domain.Security.Entities;
using ERP_Government.Domain.Security.Enums;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets.Operations;

/// <summary>
/// FR-014, contracts §2.2: the shared review queue exposes only the types the caller may
/// approve, projects submission time from the latest recorded submit decision, defaults
/// to <c>Submitted</c>, and orders oldest submission first.
/// </summary>
[TestFixture]
public class ReviewQueueQueryTests
{
    private const int CallerId = 7;
    private const int CreatorId = 11;

    private static readonly DateTimeOffset Early = new(2026, 3, 1, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Late = new(2026, 3, 2, 8, 0, 0, TimeSpan.Zero);

    private AssetOperationTestData _data = null!;

    [SetUp]
    public void SetUp() => _data = new AssetOperationTestData();

    [TearDown]
    public void TearDown() => _data.Dispose();

    [Test]
    public async Task Queue_keeps_only_the_types_the_caller_may_approve()
    {
        var receipt = SubmittedOperation(AssetOperationType.Receipt, Early);
        var registration = SubmittedOperation(AssetOperationType.Registration, Late);

        _data.Deny(PermissionCodes.AssetReceiptsApprove);

        var page = await QueueAsync();

        page.Items.Select(i => i.AssetOperationId).ShouldBe([registration.Id]);
        page.Items.ShouldNotContain(i => i.AssetOperationId == receipt.Id);
    }

    [Test]
    public async Task Queue_defaults_to_submitted_and_excludes_other_statuses()
    {
        var submitted = SubmittedOperation(AssetOperationType.Receipt, Early);
        var approved = _data.Operation(AssetOperationType.Receipt, AssetOperationStatus.Approved);
        _data.Seed(SubmitDecision(approved, Early));
        var draft = _data.Operation(AssetOperationType.Receipt, AssetOperationStatus.Draft);
        _data.Seed(SubmitDecision(draft, Early));

        var page = await QueueAsync();

        page.Items.ShouldHaveSingleItem().AssetOperationId.ShouldBe(submitted.Id);
        page.Items[0].Status.ShouldBe(AssetOperationStatus.Submitted);
    }

    [Test]
    public async Task Queue_orders_oldest_submission_first()
    {
        var later = SubmittedOperation(AssetOperationType.Receipt, Late);
        var earlier = SubmittedOperation(AssetOperationType.Receipt, Early);

        var page = await QueueAsync();

        page.Items.Select(i => i.AssetOperationId).ShouldBe([earlier.Id, later.Id]);
        page.Items[0].SubmittedAt.ShouldBe(Early);
        page.Items[1].SubmittedAt.ShouldBe(Late);
    }

    [Test]
    public async Task SubmittedAt_is_the_latest_submit_decision_of_the_operation()
    {
        var operation = _data.Operation(AssetOperationType.Receipt, AssetOperationStatus.Submitted);
        _data.Seed(
            SubmitDecision(operation, Early, step: 1),
            SubmitDecision(operation, Late, step: 2));

        var page = await QueueAsync();

        page.Items.ShouldHaveSingleItem().SubmittedAt.ShouldBe(Late);
    }

    [Test]
    public async Task Queue_filters_by_organizational_unit_of_the_creator()
    {
        var unit = new OrganizationalUnit { Code = "OU-RQ-1", Name = "إدارة المراجعة" };
        _data.Seed(unit);

        var creator = new User
        {
            Id = CreatorId,
            Login = "queue.creator@local",
            DepartmentId = unit.Id,
            RoleId = 1
        };
        _data.Seed(creator);

        var inUnit = SubmittedOperation(AssetOperationType.Receipt, Early, createdBy: CreatorId.ToString());
        var outOfUnit = SubmittedOperation(AssetOperationType.Receipt, Late, createdBy: (CreatorId + 1).ToString());

        var page = await QueueAsync(new GetReviewQueueQuery(OrganizationalUnitId: unit.Id));

        page.Items.ShouldHaveSingleItem().AssetOperationId.ShouldBe(inUnit.Id);
        page.Items.ShouldNotContain(i => i.AssetOperationId == outOfUnit.Id);
    }

    [Test]
    public async Task Queue_clamps_the_page_and_page_size()
    {
        for (var index = 0; index < 3; index++)
            SubmittedOperation(AssetOperationType.Receipt, Early.AddMinutes(index));

        var page = await QueueAsync(new GetReviewQueueQuery(Page: 0, PageSize: 500));

        page.Page.ShouldBe(1);
        page.PageSize.ShouldBe(100);
        page.TotalCount.ShouldBe(3);
        page.Items.Count.ShouldBe(3);
    }

    [Test]
    public async Task Queue_is_empty_when_the_caller_may_approve_no_type()
    {
        SubmittedOperation(AssetOperationType.Receipt, Early);

        foreach (var type in AssetOperationAuthorization.AllTypes)
            _data.Deny(AssetOperationPermissions.For(type, AssetOperationAction.Approve));

        var page = await QueueAsync();

        page.Items.ShouldBeEmpty();
        page.TotalCount.ShouldBe(0);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private Task<ERP_Government.Application.Common.Models.PaginatedList<ReviewQueueItemResponse>> QueueAsync(
        GetReviewQueueQuery? query = null) =>
        new GetReviewQueueQueryHandler(
                _data.Context,
                new AssetOperationAccessFilter(_data.Identity.Object, AssetOperationTestData.User(CallerId)))
            .Handle(query ?? new GetReviewQueueQuery(), CancellationToken.None);

    private AssetOperation SubmittedOperation(
        AssetOperationType type,
        DateTimeOffset submittedAt,
        string? createdBy = null)
    {
        var operation = _data.Operation(type, AssetOperationStatus.Submitted, createdBy: createdBy);
        _data.Seed(SubmitDecision(operation, submittedAt));
        return operation;
    }

    private static ApprovalHistory SubmitDecision(
        AssetOperation operation,
        DateTimeOffset decisionAt,
        int step = 1) => new()
    {
        DocumentType = AssetOperationHistory.DocumentType,
        DocumentId = operation.Id,
        ApprovalStep = step,
        Action = ApprovalAction.Submit,
        ApproverUserId = CreatorId,
        RequiredRole = PermissionCodes.AssetReceiptsSubmit,
        Decision = "Submitted",
        DecisionAt = decisionAt,
        EvaluationSnapshot = "{}"
    };
}
