using ERP_Government.Application.Assets.Counts.Commands.CompleteCount;
using ERP_Government.Application.Assets.Counts.Commands.RecordCountLine;
using ERP_Government.Application.Assets.Counts.Commands.ReviewCount;
using ERP_Government.Application.Assets.Counts.Commands.StartCount;
using ERP_Government.Application.Assets.Counts.Queries.GetCountLines;
using ERP_Government.Application.Assets.Operations.Commands.ApproveOperation;
using ERP_Government.Application.Assets.Operations.Commands.SubmitOperation;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Organization.Entities;

namespace ERP_Government.Application.FunctionalTests.Assets.Counts;

/// <summary>
/// T135 / FR-084…FR-090, FR-116: one comprehensive count observes the estate in
/// batches, pages its many lines back in order, freezes the system snapshot beside
/// every observation, and completes without ever moving an asset card's custody.
/// </summary>
[TestFixture]
public class CountTests : TestBase
{
    private const string PreparerLogin = "assets.count.preparer@local";
    private const string ApproverLogin = "assets.count.approver@local";
    private const string ReviewerLogin = "assets.count.reviewer@local";
    private const string ExecutorLogin = "assets.count.executor@local";

    private static readonly DateOnly OperationDate = new(2025, 1, 25);

    private int _systemLocationId;
    private int _otherLocationId;
    private int _systemEmployeeId;
    private int _systemDepartmentId;
    private int _assetGroupId;
    private readonly List<int> _assetIds = [];

    [SetUp]
    public override async Task SetUp()
    {
        await base.SetUp();
        AssetTestFixtures.ResetPreparedUsers();

        await AssetTestFixtures.EnsureAssetOperationSequenceAsync();
        await AssetTestFixtures.EnsureAssetSequenceAsync();

        _systemLocationId = await AssetTestFixtures.CreateLocationAsync("LOC-CTS-SYS");
        _otherLocationId = await AssetTestFixtures.CreateLocationAsync("LOC-CTS-OTH");
        _systemEmployeeId = await AssetTestFixtures.CreateReceiverAsync("EMP-CTS-01");
        _systemDepartmentId = await CreateDepartmentAsync("OU-CTS-01");
        _assetGroupId = await AssetTestFixtures.CreateAssetGroupAsync("GRP-CTS");

        // Twelve registered assets, all at custody A with condition Serviceable.
        for (var index = 1; index <= 12; index++)
        {
            _assetIds.Add(await AddAssetAsync($"AST-CTS-{index:D3}", _systemLocationId,
                physicalCondition: AssetCondition.Serviceable, custodyLocationId: _systemLocationId));
        }
    }

    [Test]
    public async Task A_comprehensive_count_pages_its_lines_and_never_moves_a_card()
    {
        await RunAsUserAsync(PreparerLogin, PermissionCodes.AssetCountsPrepare);
        var started = await TestApp.SendAsync(new StartCountCommand(
            OperationDate: OperationDate,
            CountType: AssetCountType.Comprehensive,
            LocationId: null,
            DepartmentId: null,
            Notes: "جرد فعال شامل — اختبار الترقيم"));
        started.Succeeded.ShouldBeTrue($"{started.Code}: {string.Join(", ", started.Errors)}");
        var countOperationId = started.Value!;

        // Two observed cards: one matching its snapshot, one observed at the wrong site.
        foreach (var assetId in _assetIds.Take(2))
        {
            var recorded = await RecordAsync(countOperationId, assetId,
                AssetCountFoundState.Found,
                physicalLocation: assetId == _assetIds[0] ? _systemLocationId : _otherLocationId,
                condition: AssetCondition.Serviceable);
            recorded.Succeeded.ShouldBeTrue($"{recorded.Code}: {string.Join(", ", recorded.Errors)}");
        }

        // Ten unregistered items found on the floor (FR-087).
        for (var index = 1; index <= 10; index++)
        {
            var recorded = await TestApp.SendAsync(new RecordCountLineCommand(
                AssetOperationId: countOperationId,
                AssetId: null,
                UnregisteredDescription: $"واقعة غير مسجَّلة {index}",
                ObservedSerialNumber: $"SN-CTS-{index:D3}",
                PhysicalLocationId: _systemLocationId,
                PhysicalEmployeeId: null,
                PhysicalDepartmentId: null,
                PhysicalCondition: AssetCondition.Serviceable,
                FoundState: AssetCountFoundState.Found,
                DiscrepancyNotes: null));
            recorded.Succeeded.ShouldBeTrue($"{recorded.Code}: {string.Join(", ", recorded.Errors)}");
        }

        var submitted = await SubmitAndApproveAsync(countOperationId);
        submitted.Succeeded.ShouldBeTrue($"{submitted.Code}: {string.Join(", ", submitted.Errors)}");

        await RunAsUserAsync(ReviewerLogin, PermissionCodes.AssetCountsReview);
        var reviewed = await ReviewAsync(countOperationId);
        reviewed.Succeeded.ShouldBeTrue($"{reviewed.Code}: {string.Join(", ", reviewed.Errors)}");

        await RunAsUserAsync(ExecutorLogin, PermissionCodes.AssetCountsExecute);
        var completed = await CompleteAsync(countOperationId);
        completed.Succeeded.ShouldBeTrue($"{completed.Code}: {string.Join(", ", completed.Errors)}");

        // FR-090: a completed count is itself the record — status Completed, executed
        // by the completing user, and nothing else about the cards has moved.
        var operation = await TestApp.FindAsync<AssetOperation>(countOperationId);
        operation.ShouldNotBeNull();
        operation!.Status.ShouldBe(AssetOperationStatus.Completed);
        operation.ExecutedById.ShouldBe(TestApp.GetUserId());
        operation.HasLedgerEffect().ShouldBeFalse();

        var count = await TestApp.FindAsync<AssetCount>(countOperationId);
        count.ShouldNotBeNull();
        count!.CompletedAt.ShouldNotBeNull();

        // FR-116: 22 lines, page 2 through the fixed page size, ordered by line number.
        var page = await TestApp.SendAsync(new GetCountLinesQuery(
            AssetOperationId: countOperationId,
            Page: 2,
            PageSize: 10));
        page.Succeeded.ShouldBeTrue($"{page.Code}: {string.Join(", ", page.Errors)}");
        var lines = page.Value!;
        lines.TotalCount.ShouldBe(22);
        lines.TotalPages.ShouldBe(3);
        lines.Items.Count.ShouldBe(10);
        lines.Items[0].LineNumber.ShouldBe(11);
        lines.Items[^1].LineNumber.ShouldBe(20);

        // The frozen system snapshot beside every observation (FR-085).
        var storedLines = await TestApp.WhereAsync<AssetCountLine>(
            l => l.AssetOperationId == countOperationId);
        storedLines.Count.ShouldBe(22);

        var matchedLine = storedLines.Single(l => l.AssetId == _assetIds[0]);
        matchedLine.IsMatch.ShouldBe(true);
        matchedLine.SystemLocationId.ShouldBe(_systemLocationId);
        matchedLine.SystemEmployeeId.ShouldBe(_systemEmployeeId);
        matchedLine.SystemDepartmentId.ShouldBe(_systemDepartmentId);
        matchedLine.SystemCondition.ShouldBe(AssetCondition.Serviceable);
        matchedLine.PhysicalLocationId.ShouldBe(_systemLocationId);

        var movedLine = storedLines.Single(l => l.AssetId == _assetIds[1]);
        movedLine.IsMatch.ShouldBe(false);
        movedLine.PhysicalLocationId.ShouldBe(_otherLocationId);

        var unregisteredLine = storedLines.First(l => l.AssetId is null);
        unregisteredLine.IsMatch.ShouldBe(false);
        unregisteredLine.SystemLocationId.ShouldBeNull();
        unregisteredLine.UnregisteredDescription.ShouldNotBeNull();

        // FR-088/FR-090: observation only — no card moved.
        foreach (var assetId in _assetIds.Take(2))
        {
            var card = await TestApp.FindAsync<Asset>(assetId);
            card.ShouldNotBeNull();
            card!.LocationId.ShouldBe(_systemLocationId);
            card.DepartmentId.ShouldBe(_systemDepartmentId);
            card.EmployeeId.ShouldBe(_systemEmployeeId);
            card.Condition.ShouldBe(AssetCondition.Serviceable);
        }
    }

    [Test]
    public async Task Completing_a_count_with_an_unexamined_line_is_refused()
    {
        await RunAsUserAsync(PreparerLogin,
            PermissionCodes.AssetCountsPrepare,
            PermissionCodes.AssetCountsSubmit);
        var started = await TestApp.SendAsync(new StartCountCommand(
            OperationDate: OperationDate,
            CountType: AssetCountType.Partial,
            LocationId: _systemLocationId,
            DepartmentId: null,
            Notes: "جرد جزئي"));
        started.Succeeded.ShouldBeTrue($"{started.Code}: {string.Join(", ", started.Errors)}");
        var countOperationId = started.Value!;

        var recorded = await RecordAsync(countOperationId, _assetIds[0],
            AssetCountFoundState.NotExamined,
            physicalLocation: null,
            condition: null);
        recorded.Succeeded.ShouldBeTrue($"{recorded.Code}: {string.Join(", ", recorded.Errors)}");

        var submitted = await SubmitAndApproveAsync(countOperationId);
        submitted.Succeeded.ShouldBeTrue($"{submitted.Code}: {string.Join(", ", submitted.Errors)}");

        var count = await TestApp.FindAsync<AssetCount>(countOperationId);
        count.ShouldNotBeNull();
        var unexamined = await TestApp.WhereAsync<AssetCountLine>(
            l => l.AssetOperationId == countOperationId
                && l.FoundState == AssetCountFoundState.NotExamined);

        unexamined.Count.ShouldBe(1);
        unexamined[0].IsMatch.ShouldBeNull();
        await RunAsUserAsync(ExecutorLogin, PermissionCodes.AssetCountsExecute);
        var completed = await CompleteAsync(countOperationId);
        completed.Succeeded.ShouldBeFalse();
        completed.Code.ShouldBe(ErrorCodes.Assets.CountHasUncountedLines);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private async Task<Result> RecordAsync(
        int countOperationId,
        int assetId,
        AssetCountFoundState foundState,
        int? physicalLocation,
        AssetCondition? condition) =>
        await TestApp.SendAsync(new RecordCountLineCommand(
            AssetOperationId: countOperationId,
            AssetId: assetId,
            UnregisteredDescription: null,
            ObservedSerialNumber: null,
            PhysicalLocationId: physicalLocation,
            PhysicalEmployeeId: foundState == AssetCountFoundState.Found && physicalLocation == _systemLocationId
                ? _systemEmployeeId
                : null,
            PhysicalDepartmentId: foundState == AssetCountFoundState.Found && physicalLocation == _systemLocationId
                ? _systemDepartmentId
                : null,
            PhysicalCondition: condition,
            FoundState: foundState,
            DiscrepancyNotes: foundState == AssetCountFoundState.Found && physicalLocation != _systemLocationId
                ? "موجود في موقع غير متوقَّع"
                : null));

    private async Task<int> AddAssetAsync(
        string code,
        int locationId,
        AssetCondition physicalCondition,
        int custodyLocationId)
    {
        var asset = new Asset
        {
            Code = code,
            Name = $"أصل {code}",
            AssetGroupId = _assetGroupId,
            Status = AssetAssetStatus.Active,
            IsActive = true,
            LocationId = custodyLocationId,
            EmployeeId = _systemEmployeeId,
            DepartmentId = _systemDepartmentId,
            Condition = physicalCondition
        };
        await TestApp.AddAsync(asset);
        return asset.Id;
    }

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

    private static async Task<int> CreateDepartmentAsync(string code)
    {
        var department = new OrganizationalUnit
        {
            Code = code,
            Name = $"إدارة {code}",
            IsActive = true
        };
        await TestApp.AddAsync(department);
        return department.Id;
    }
}
