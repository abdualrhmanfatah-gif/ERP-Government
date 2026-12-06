using ERP_Government.Application.Assets.Operations.Common;
using ERP_Government.Application.Assets.Operations.Queries.GetAssetOperations;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Application.UnitTests.Assets.Counts;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Organization.Entities;
using ERP_Government.Domain.Security.Entities;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets.Operations;

/// <summary>
/// FR-014, DEP-036: the shared operations list is the union of the types the caller may
/// read, filtered server-side by asset, group, creator, approver, and unit, newest first.
/// </summary>
[TestFixture]
public class SharedOperationsListQueryTests
{
    private const int CallerId = 7;
    private const int CreatorId = 101;
    private const int ApproverId = 202;

    private AssetOperationTestData _data = null!;

    [SetUp]
    public void SetUp() => _data = new AssetOperationTestData();

    [TearDown]
    public void TearDown() => _data.Dispose();

    [Test]
    public async Task List_keeps_only_the_types_the_caller_may_view()
    {
        var receipt = Operation(AssetOperationType.Receipt);
        var registration = Operation(AssetOperationType.Registration);

        _data.Deny(PermissionCodes.AssetReceiptsView);

        var page = await ListAsync();

        page.Items.Select(i => i.AssetOperationId).ShouldBe([registration.Id]);
        page.Items.ShouldNotContain(i => i.AssetOperationId == receipt.Id);
    }

    [Test]
    public async Task List_is_empty_when_the_caller_may_view_no_type()
    {
        Operation(AssetOperationType.Receipt);
        Operation(AssetOperationType.Registration);

        foreach (var type in AssetOperationAuthorization.AllTypes)
            _data.Deny(AssetOperationPermissions.For(type, AssetOperationAction.View));

        var page = await ListAsync();

        page.Items.ShouldBeEmpty();
        page.TotalCount.ShouldBe(0);
    }

    [Test]
    public async Task List_orders_newest_operation_date_first_then_newest_id()
    {
        var oldest = Operation(AssetOperationType.Registration, new DateOnly(2026, 3, 1));
        var newer = Operation(AssetOperationType.Registration, new DateOnly(2026, 3, 3));
        var newest = Operation(AssetOperationType.Registration, new DateOnly(2026, 3, 3));

        var page = await ListAsync();

        page.Items.Select(i => i.AssetOperationId).ShouldBe(
            [newest.Id, newer.Id, oldest.Id]);
    }

    [Test]
    public async Task List_filters_by_asset_through_the_type_line_tables()
    {
        var asset = _data.SeedAsset("AST-LIST");
        var withAsset = Operation(AssetOperationType.Registration);
        var withoutAsset = Operation(AssetOperationType.Registration);

        _data.Seed(new AssetRegistrationLine
        {
            AssetOperationId = withAsset.Id,
            LineNumber = 1,
            AssetId = asset.Id,
            Asset = asset
        });

        var page = await ListAsync(new GetAssetOperationsQuery(AssetId: asset.Id));

        page.Items.ShouldHaveSingleItem().AssetOperationId.ShouldBe(withAsset.Id);
        page.Items.ShouldNotContain(i => i.AssetOperationId == withoutAsset.Id);
        page.Items[0].LineCount.ShouldBe(1);
    }

    [Test]
    public async Task List_filters_by_asset_group_through_the_asset_on_the_line()
    {
        var group = new AssetGroup { Code = "GRP-LIST", Name = "مجموعة" };
        _data.Seed(group);
        var asset = _data.SeedAsset("AST-GRP");
        asset.AssetGroupId = group.Id;
        _data.Context.SaveChanges();

        var withGroup = Operation(AssetOperationType.Registration);
        var withoutGroup = Operation(AssetOperationType.Registration);

        _data.Seed(new AssetRegistrationLine
        {
            AssetOperationId = withGroup.Id,
            LineNumber = 1,
            AssetId = asset.Id,
            Asset = asset
        });

        var page = await ListAsync(new GetAssetOperationsQuery(AssetGroupId: group.Id));

        page.Items.ShouldHaveSingleItem().AssetOperationId.ShouldBe(withGroup.Id);
        page.Items.ShouldNotContain(i => i.AssetOperationId == withoutGroup.Id);
    }

    [Test]
    public async Task List_filters_by_the_creators_organizational_unit_and_projects_names()
    {
        var unit = new OrganizationalUnit { Code = "OU-LIST", Name = "إدارة المشتريات" };
        _data.Seed(unit);
        _data.Seed(new User
        {
            Id = CreatorId,
            Login = "creator@local",
            DepartmentId = unit.Id,
            RoleId = 1
        });

        var inUnit = Operation(
            AssetOperationType.Registration, createdBy: CreatorId.ToString());
        var outOfUnit = Operation(
            AssetOperationType.Registration, createdBy: (CreatorId + 1).ToString());

        var page = await ListAsync(new GetAssetOperationsQuery(OrganizationalUnitId: unit.Id));

        var item = page.Items.ShouldHaveSingleItem();
        item.AssetOperationId.ShouldBe(inUnit.Id);
        item.CreatedByUserId.ShouldBe(CreatorId);
        item.CreatedByName.ShouldBe("creator@local");
        item.OrganizationalUnitId.ShouldBe(unit.Id);
        item.OrganizationalUnitName.ShouldBe("إدارة المشتريات");
        page.Items.ShouldNotContain(i => i.AssetOperationId == outOfUnit.Id);
    }

    [Test]
    public async Task List_filters_by_creator_and_approver()
    {
        var creator = Operation(
            AssetOperationType.Registration, createdBy: CreatorId.ToString());
        var approver = Operation(
            AssetOperationType.Registration, approvedById: ApproverId);
        Operation(AssetOperationType.Registration);

        var byCreator = await ListAsync(new GetAssetOperationsQuery(CreatedById: CreatorId));
        byCreator.Items.ShouldHaveSingleItem().AssetOperationId.ShouldBe(creator.Id);

        var byApprover = await ListAsync(new GetAssetOperationsQuery(ApprovedById: ApproverId));
        byApprover.Items.ShouldHaveSingleItem().AssetOperationId.ShouldBe(approver.Id);
    }

    [Test]
    public async Task List_marks_an_operation_that_already_has_a_reversal()
    {
        var original = Operation(AssetOperationType.Registration);
        var untouched = Operation(AssetOperationType.Registration);

        var reversal = Operation(AssetOperationType.Registration);
        reversal.ReversalOfOperationId = original.Id;
        _data.Context.SaveChanges();

        var page = await ListAsync();

        page.Items.Single(i => i.AssetOperationId == original.Id).HasReversal.ShouldBeTrue();
        page.Items.Single(i => i.AssetOperationId == untouched.Id).HasReversal.ShouldBeFalse();
    }

    [Test]
    public async Task List_filters_by_type_status_and_operation_date()
    {
        Operation(AssetOperationType.Receipt, new DateOnly(2026, 3, 1));
        var inRange = Operation(
            AssetOperationType.Registration,
            new DateOnly(2026, 3, 15),
            status: AssetOperationStatus.Approved);
        Operation(AssetOperationType.Registration, new DateOnly(2026, 4, 1), status: AssetOperationStatus.Draft);

        var page = await ListAsync(new GetAssetOperationsQuery(
            Type: AssetOperationType.Registration,
            Status: AssetOperationStatus.Approved,
            FromDate: new DateOnly(2026, 3, 10),
            ToDate: new DateOnly(2026, 3, 20)));

        page.Items.ShouldHaveSingleItem().AssetOperationId.ShouldBe(inRange.Id);
    }

    [Test]
    public async Task List_clamps_paging_and_keeps_the_full_count()
    {
        for (var index = 0; index < 3; index++)
            Operation(AssetOperationType.Registration);

        var page = await ListAsync(new GetAssetOperationsQuery(Page: 0, PageSize: 500));

        page.Page.ShouldBe(1);
        page.PageSize.ShouldBe(100);
        page.TotalCount.ShouldBe(3);
        page.Items.Count.ShouldBe(3);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private Task<PaginatedList<AssetOperationListResponse>> ListAsync(
        GetAssetOperationsQuery? query = null) =>
        new GetAssetOperationsQueryHandler(
                _data.Context,
                new AssetOperationAccessFilter(
                    _data.Identity.Object, AssetOperationTestData.User(CallerId)))
            .Handle(query ?? new GetAssetOperationsQuery(), CancellationToken.None);

    private AssetOperation Operation(
        AssetOperationType type,
        DateOnly? date = null,
        string? createdBy = null,
        int? approvedById = null,
        AssetOperationStatus status = AssetOperationStatus.Draft)
    {
        var operation = _data.Operation(
            type, status, createdBy: createdBy, approvedById: approvedById);

        if (date is { } operationDate)
        {
            operation.OperationDate = operationDate;
            _data.Context.SaveChanges();
        }

        return operation;
    }
}
