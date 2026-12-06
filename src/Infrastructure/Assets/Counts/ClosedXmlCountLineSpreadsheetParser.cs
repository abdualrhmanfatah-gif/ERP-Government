using ClosedXML.Excel;
using ERP_Government.Application.Assets.Counts.Common;
using ERP_Government.Domain.Assets.Enums;

namespace ERP_Government.Infrastructure.Assets.Counts;

/// <summary>
/// ClosedXML implementation of the count-line workbook (T077). It only reads cells and
/// maps them to <see cref="CountLineImportRow"/>; every business rule stays in the
/// import command so row errors remain canonical.
/// </summary>
public sealed class ClosedXmlCountLineSpreadsheetParser
    : ICountLineSpreadsheetParser, ICountLineSpreadsheetTemplate
{
    private const int HeaderRow = 1;
    private const int FirstDataRow = 2;

    public IReadOnlyList<CountLineImportRow> Parse(Stream stream)
    {
        using var workbook = new XLWorkbook(stream);
        var sheet = workbook.Worksheet(1);
        EnsureTemplate(sheet);

        var rows = new List<CountLineImportRow>();
        var lastRow = sheet.LastRowUsed()?.RowNumber() ?? HeaderRow;

        for (var rowNumber = FirstDataRow; rowNumber <= lastRow; rowNumber++)
        {
            var row = sheet.Row(rowNumber);
            if (IsBlank(row))
                continue;

            rows.Add(new CountLineImportRow(
                ReadInt(row, 1) ?? 0,
                ReadText(row, 2),
                ReadText(row, 3),
                ReadText(row, 4),
                ReadInt(row, 5),
                ReadInt(row, 6),
                ReadInt(row, 7),
                ReadEnum<AssetCondition>(row, 8),
                ReadEnum<AssetCountFoundState>(row, 9),
                ReadText(row, 10),
                ReadBase64(row, 11)));
        }

        return rows;
    }

    public byte[] Create()
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("الجرد");

        for (var column = 1; column <= CountLineImportTemplate.Headers.Length; column++)
        {
            var cell = sheet.Cell(HeaderRow, column);
            cell.Value = CountLineImportTemplate.Headers[column - 1];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#E8EEF7");
        }

        sheet.Columns().AdjustToContents();

        using var buffer = new MemoryStream();
        workbook.SaveAs(buffer);
        return buffer.ToArray();
    }

    private static void EnsureTemplate(IXLWorksheet sheet)
    {
        for (var column = 1; column <= CountLineImportTemplate.Headers.Length; column++)
        {
            var actual = sheet.Cell(HeaderRow, column).GetString().Trim();
            if (!string.Equals(actual, CountLineImportTemplate.Headers[column - 1], StringComparison.Ordinal))
                throw new FormatException(
                    $"Unexpected count import header at column {column}: '{actual}'.");
        }
    }

    private static bool IsBlank(IXLRow row) =>
        Enumerable.Range(1, CountLineImportTemplate.Headers.Length)
            .All(column => string.IsNullOrWhiteSpace(row.Cell(column).GetFormattedString()));

    private static string? ReadText(IXLRow row, int column)
    {
        var value = row.Cell(column).GetFormattedString().Trim();
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }

    private static int? ReadInt(IXLRow row, int column)
    {
        var cell = row.Cell(column);
        if (cell.IsEmpty())
            return null;

        if (cell.DataType == XLDataType.Number && cell.GetDouble() is var number
            && Math.Abs(number % 1) < double.Epsilon)
            return (int)number;

        return int.TryParse(cell.GetFormattedString().Trim(), out var parsed) ? parsed : null;
    }

    private static TEnum? ReadEnum<TEnum>(IXLRow row, int column)
        where TEnum : struct, Enum
    {
        var value = ReadText(row, column);
        return value is not null && Enum.TryParse<TEnum>(value, ignoreCase: true, out var parsed)
            ? parsed
            : null;
    }

    private static byte[]? ReadBase64(IXLRow row, int column)
    {
        var value = ReadText(row, column);
        if (value is null)
            return null;

        try
        {
            return Convert.FromBase64String(value);
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
