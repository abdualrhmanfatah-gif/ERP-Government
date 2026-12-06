using ERP_Government.Application.Assets.Counts.Commands.ImportCountLines;
using ERP_Government.Application.Assets.Counts.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Exceptions;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets.Counts;

/// <summary>
/// FR-089: the count-line import validates every row before it saves anything. One bad
/// row fails the whole workbook with <c>rows.{index}.{field}</c> keys (1-based), a row
/// never invents a registered asset, and the workbook is bounded.
/// </summary>
[TestFixture]
public class CountImportValidationTests
{
    private const int CounterId = 10;

    private AssetOperationTestData _data = null!;

    [SetUp]
    public void SetUp() => _data = new AssetOperationTestData();

    [TearDown]
    public void TearDown() => _data.Dispose();

    private Task<ERP_Government.Application.Common.Models.Result<CountImportResult>> ImportAsync(
        int operationId,
        ICountLineSpreadsheetParser parser) =>
        new ImportCountLinesCommandHandler(
                _data.Context, parser, AssetOperationTestData.User(CounterId))
            .Handle(
                new ImportCountLinesCommand(operationId, new MemoryStream()),
                CancellationToken.None);

    [Test]
    public async Task Import_validates_every_row_before_saving_anything()
    {
        var (operation, _) = _data.SeedCount();
        var asset = _data.SeedAsset("AST-IMP-1");
        var existing = SeedLine(operation.Id, 1, asset.Id);

        var parser = new StubParser(
            ValidRow(lineNumber: 1, rowVersion: existing.RowVersion),
            ValidRow(lineNumber: 2, foundState: null));

        var exception = await Should.ThrowAsync<ValidationException>(
            () => ImportAsync(operation.Id, parser));

        exception.Errors.Keys.ShouldBe(["rows.2.foundState"], ignoreOrder: true);

        // The failed workbook persisted nothing: the existing line is untouched and
        // the unregistered row was never added.
        _data.Context.ChangeTracker.Clear();
        _data.Table<AssetCountLine>().ShouldHaveSingleItem().LineNumber.ShouldBe(1);
        _data.Table<AssetCountLine>().Single().FoundState.ShouldBe(AssetCountFoundState.NotExamined);
    }

    [Test]
    public async Task Import_updates_a_registered_line_and_creates_an_unregistered_item()
    {
        var (operation, _) = _data.SeedCount();
        var asset = _data.SeedAsset("AST-IMP-2");
        var existing = SeedLine(operation.Id, 1, asset.Id);
        var location = _data.SeedLocation("LOC-IMP", "موقع الجرد");

        var parser = new StubParser(
            ValidRow(lineNumber: 1, rowVersion: existing.RowVersion, foundState: AssetCountFoundState.Found),
            UnregisteredRow(location.Id));

        var result = await ImportAsync(operation.Id, parser);

        result.Succeeded.ShouldBeTrue();
        var value = result.Value!;
        value.ProcessedRows.ShouldBe(2);
        value.UpdatedLines.ShouldBe(1);
        value.CreatedLines.ShouldBe(1);
        value.RowVersion.ShouldNotBeEmpty();

        var lines = _data.Table<AssetCountLine>().OrderBy(l => l.LineNumber).ToList();
        lines.Count.ShouldBe(2);

        lines[0].Id.ShouldBe(existing.Id);
        lines[0].FoundState.ShouldBe(AssetCountFoundState.Found);
        lines[0].CountedById.ShouldBe(CounterId);
        lines[0].CountedAt.HasValue.ShouldBeTrue();

        lines[1].LineNumber.ShouldBe(2);
        lines[1].AssetId.ShouldBeNull();
        lines[1].UnregisteredDescription.ShouldBe("طابعة غير مسجلة");
        lines[1].PhysicalLocationId.ShouldBe(location.Id);
        lines[1].IsMatch.ShouldBe(false);
        lines[1].SystemLocationId.ShouldBeNull();
    }

    [Test]
    public async Task Import_refuses_more_rows_than_the_workbook_limit()
    {
        var (operation, _) = _data.SeedCount();
        var location = _data.SeedLocation("LOC-MAX", "موقع");

        var rows = Enumerable
            .Range(0, ImportCountLinesCommandHandler.MaxRows + 1)
            .Select(_ => UnregisteredRow(location.Id))
            .ToList();

        var result = await ImportAsync(operation.Id, new StubParser(rows.ToArray()));

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.CountImportTooManyRows);
        _data.Table<AssetCountLine>().ShouldBeEmpty();
    }

    [Test]
    public async Task Import_refuses_an_empty_workbook()
    {
        var (operation, _) = _data.SeedCount();

        var result = await ImportAsync(operation.Id, new StubParser([]));

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.CountImportTemplateInvalid);
    }

    [Test]
    public async Task Import_translates_an_unreadable_workbook_to_a_template_error()
    {
        var (operation, _) = _data.SeedCount();

        var result = await ImportAsync(operation.Id, new ThrowingParser());

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.CountImportTemplateInvalid);
    }

    [Test]
    public async Task Import_refuses_a_row_for_an_unknown_line_number()
    {
        var (operation, _) = _data.SeedCount();

        var exception = await Should.ThrowAsync<ValidationException>(
            () => ImportAsync(operation.Id, new StubParser(ValidRow(lineNumber: 99))));

        exception.Errors.Keys.ShouldBe(["rows.1.lineNumber"], ignoreOrder: true);
    }

    [Test]
    public async Task Import_refuses_a_row_with_a_stale_version()
    {
        var (operation, _) = _data.SeedCount();
        var asset = _data.SeedAsset("AST-STALE");
        SeedLine(operation.Id, 1, asset.Id);

        var exception = await Should.ThrowAsync<ValidationException>(
            () => ImportAsync(
                operation.Id,
                new StubParser(ValidRow(lineNumber: 1, rowVersion: [9, 9, 9, 9]))));

        exception.Errors.Keys.ShouldBe(["rows.1.rowVersion"], ignoreOrder: true);
    }

    [Test]
    public async Task Import_refuses_an_unregistered_row_without_a_description()
    {
        var (operation, _) = _data.SeedCount();
        var location = _data.SeedLocation("LOC-DESC", "موقع");

        var exception = await Should.ThrowAsync<ValidationException>(
            () => ImportAsync(
                operation.Id,
                new StubParser(UnregisteredRow(location.Id, description: null))));

        exception.Errors.Keys.ShouldBe(["rows.1.unregisteredDescription"], ignoreOrder: true);
    }

    [Test]
    public async Task Import_refuses_an_unregistered_row_without_a_location()
    {
        var (operation, _) = _data.SeedCount();

        var exception = await Should.ThrowAsync<ValidationException>(
            () => ImportAsync(
                operation.Id,
                new StubParser(UnregisteredRow(locationId: null))));

        exception.Errors.Keys.ShouldBe(["rows.1.physicalLocationId"], ignoreOrder: true);
    }

    [Test]
    public async Task Import_refuses_a_row_with_an_unknown_physical_location()
    {
        var (operation, _) = _data.SeedCount();

        var exception = await Should.ThrowAsync<ValidationException>(
            () => ImportAsync(operation.Id, new StubParser(UnregisteredRow(locationId: 999))));

        exception.Errors.Keys.ShouldBe(["rows.1.physicalLocationId"], ignoreOrder: true);
    }

    [Test]
    public async Task Import_refuses_a_completed_count()
    {
        var (operation, _) = _data.SeedCount(status: AssetOperationStatus.Completed);
        var location = _data.SeedLocation("LOC-DONE", "موقع");

        var result = await ImportAsync(operation.Id, new StubParser(UnregisteredRow(location.Id)));

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.CountAlreadyCompleted);
        _data.Table<AssetCountLine>().ShouldBeEmpty();
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private AssetCountLine SeedLine(int operationId, int lineNumber, int assetId)
    {
        var line = new AssetCountLine
        {
            AssetOperationId = operationId,
            LineNumber = lineNumber,
            AssetId = assetId,
            FoundState = AssetCountFoundState.NotExamined
        };

        _data.Seed(line);
        return line;
    }

    private static CountLineImportRow ValidRow(
        int lineNumber,
        byte[]? rowVersion = null,
        AssetCountFoundState? foundState = AssetCountFoundState.Found) => new(
        LineNumber: lineNumber,
        AssetCode: null,
        UnregisteredDescription: null,
        ObservedSerialNumber: null,
        PhysicalLocationId: null,
        PhysicalEmployeeId: null,
        PhysicalDepartmentId: null,
        PhysicalCondition: null,
        FoundState: foundState,
        DiscrepancyNotes: null,
        RowVersion: rowVersion);

    private static CountLineImportRow UnregisteredRow(
        int? locationId,
        string? description = "طابعة غير مسجلة") => new(
        LineNumber: 0,
        AssetCode: null,
        UnregisteredDescription: description,
        ObservedSerialNumber: "SN-IMP-1",
        PhysicalLocationId: locationId,
        PhysicalEmployeeId: null,
        PhysicalDepartmentId: null,
        PhysicalCondition: AssetCondition.Serviceable,
        FoundState: AssetCountFoundState.Found,
        DiscrepancyNotes: null,
        RowVersion: null);

    private sealed class StubParser(params CountLineImportRow[] rows) : ICountLineSpreadsheetParser
    {
        private readonly IReadOnlyList<CountLineImportRow> _rows = rows;

        public IReadOnlyList<CountLineImportRow> Parse(Stream stream) => _rows;
    }

    private sealed class ThrowingParser : ICountLineSpreadsheetParser
    {
        public IReadOnlyList<CountLineImportRow> Parse(Stream stream) =>
            throw new FormatException("not a workbook");
    }
}
