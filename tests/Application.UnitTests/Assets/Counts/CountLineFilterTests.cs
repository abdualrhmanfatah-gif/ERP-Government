using ERP_Government.Application.Assets.Counts.Queries.GetCountLines;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets.Counts;

/// <summary>
/// FR-116: the count-line page composes its filters over the whole document, keeps the
/// ordering stable, and clamps paging so the server never streams an unbounded result.
/// </summary>
[TestFixture]
public class CountLineFilterTests
{
    private AssetOperationTestData _data = null!;
    private AssetOperation _operation = null!;
    private int _assetLineId;
    private int _discrepantLineId;
    private int _unregisteredLineId;
    private int _unexaminedLineId;

    [SetUp]
    public void SetUp()
    {
        _data = new AssetOperationTestData();
        (_operation, _) = _data.SeedCount();

        var location = _data.SeedLocation("LOC-FLT", "موقع الفلترة");
        var otherLocation = _data.SeedLocation("LOC-OTHER", "موقع آخر");
        var matching = _data.SeedAsset("AST-FLT-1", locationId: location.Id);
        var discrepant = _data.SeedAsset("AST-FLT-2", locationId: location.Id);
        var unexamined = _data.SeedAsset("AST-FLT-3", locationId: location.Id);

        _assetLineId = SeedLine(
            1, matching.Id, AssetCountFoundState.Found, isMatch: true,
            systemLocationId: location.Id, physicalLocationId: location.Id).Id;

        _discrepantLineId = SeedLine(
            2, discrepant.Id, AssetCountFoundState.NotFound, isMatch: false,
            systemLocationId: location.Id, physicalLocationId: otherLocation.Id).Id;

        _unregisteredLineId = SeedLine(
            3, null, AssetCountFoundState.Found, isMatch: false,
            physicalLocationId: otherLocation.Id,
            description: "طابعة قديمة غير مسجلة",
            serial: "SN-FLT-77").Id;

        _unexaminedLineId = SeedLine(
            4, unexamined.Id, AssetCountFoundState.NotExamined, isMatch: null,
            systemLocationId: location.Id).Id;
    }

    [TearDown]
    public void TearDown() => _data.Dispose();

    private Task<ERP_Government.Application.Common.Models.Result<
        ERP_Government.Application.Common.Models.PaginatedList<CountLineResponse>>> QueryAsync(
        GetCountLinesQuery? query = null) =>
        new GetCountLinesQueryHandler(_data.Context)
            .Handle(query ?? new GetCountLinesQuery(_operation.Id), CancellationToken.None);

    [Test]
    public async Task Default_page_returns_every_line_ordered_by_line_number()
    {
        var result = await QueryAsync();

        result.Succeeded.ShouldBeTrue();
        result.Value!.Items.Select(l => l.Id).ShouldBe(
            [_assetLineId, _discrepantLineId, _unregisteredLineId, _unexaminedLineId]);
        result.Value.TotalCount.ShouldBe(4);
    }

    [Test]
    public async Task FoundState_filter_keeps_only_the_matching_observation()
    {
        var result = await QueryAsync(
            new GetCountLinesQuery(_operation.Id, FoundState: AssetCountFoundState.NotExamined));

        result.Value!.Items.ShouldHaveSingleItem().Id.ShouldBe(_unexaminedLineId);
        result.Value.TotalCount.ShouldBe(1);
    }

    [Test]
    public async Task IsMatch_filter_separates_discrepancies_from_matches()
    {
        var result = await QueryAsync(new GetCountLinesQuery(_operation.Id, IsMatch: false));

        result.Value!.Items.Select(l => l.Id).ShouldBe(
            [_discrepantLineId, _unregisteredLineId]);
    }

    [Test]
    public async Task PhysicalLocation_filter_keeps_the_observed_location()
    {
        var otherLocationId = _data.Table<AssetCountLine>().Single(l => l.Id == _discrepantLineId)
            .PhysicalLocationId!.Value;

        var result = await QueryAsync(
            new GetCountLinesQuery(_operation.Id, PhysicalLocationId: otherLocationId));

        result.Value!.Items.Select(l => l.Id).ShouldBe(
            [_discrepantLineId, _unregisteredLineId]);
    }

    [Test]
    public async Task Asset_filter_keeps_the_registered_asset()
    {
        var assetId = _data.Table<AssetCountLine>().Single(l => l.Id == _discrepantLineId).AssetId!.Value;

        var result = await QueryAsync(new GetCountLinesQuery(_operation.Id, AssetId: assetId));

        result.Value!.Items.ShouldHaveSingleItem().Id.ShouldBe(_discrepantLineId);
    }

    [Test]
    public async Task Search_matches_an_asset_code_or_name()
    {
        var byCode = await QueryAsync(new GetCountLinesQuery(_operation.Id, Search: "AST-FLT-2"));

        byCode.Value!.Items.ShouldHaveSingleItem().Id.ShouldBe(_discrepantLineId);

        var byName = await QueryAsync(new GetCountLinesQuery(_operation.Id, Search: "أصل AST-FLT-1"));

        byName.Value!.Items.ShouldHaveSingleItem().Id.ShouldBe(_assetLineId);
    }

    [Test]
    public async Task Search_matches_an_unregistered_description_or_serial()
    {
        var byDescription = await QueryAsync(
            new GetCountLinesQuery(_operation.Id, Search: "طابعة قديمة"));

        byDescription.Value!.Items.ShouldHaveSingleItem().Id.ShouldBe(_unregisteredLineId);

        var bySerial = await QueryAsync(new GetCountLinesQuery(_operation.Id, Search: "SN-FLT-77"));

        bySerial.Value!.Items.ShouldHaveSingleItem().Id.ShouldBe(_unregisteredLineId);
    }

    [Test]
    public async Task Paging_clamps_the_page_and_page_size_while_keeping_the_full_count()
    {
        var result = await QueryAsync(
            new GetCountLinesQuery(_operation.Id, Page: 0, PageSize: 500));

        result.Value!.Page.ShouldBe(1);
        result.Value.PageSize.ShouldBe(200);
        result.Value.TotalCount.ShouldBe(4);
        result.Value.Items.Count.ShouldBe(4);
    }

    [Test]
    public async Task Paging_honours_the_requested_slice()
    {
        var result = await QueryAsync(new GetCountLinesQuery(_operation.Id, Page: 2, PageSize: 2));

        result.Value!.Items.Select(l => l.Id).ShouldBe(
            [_unregisteredLineId, _unexaminedLineId]);
        result.Value.TotalCount.ShouldBe(4);
        result.Value.HasPreviousPage.ShouldBeTrue();
        result.Value.HasNextPage.ShouldBeFalse();
    }

    [Test]
    public async Task A_missing_count_is_reported_as_not_found()
    {
        var result = await QueryAsync(new GetCountLinesQuery(AssetOperationId: int.MaxValue));

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.CountNotFound);
    }

    private AssetCountLine SeedLine(
        int lineNumber,
        int? assetId,
        AssetCountFoundState foundState,
        bool? isMatch,
        int? systemLocationId = null,
        int? physicalLocationId = null,
        string? description = null,
        string? serial = null)
    {
        var line = new AssetCountLine
        {
            AssetOperationId = _operation.Id,
            LineNumber = lineNumber,
            AssetId = assetId,
            UnregisteredDescription = description,
            ObservedSerialNumber = serial,
            SystemLocationId = systemLocationId,
            PhysicalLocationId = physicalLocationId,
            FoundState = foundState,
            IsMatch = isMatch
        };

        _data.Seed(line);
        return line;
    }
}
