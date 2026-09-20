using ClosedXML.Excel;
using ClosedXML.Excel.Drawings;
using ERP_Government.Application.Accounting.Reports.Common;
using System;
using System.IO;
using System.Linq;

namespace ERP_Government.Infrastructure.Services;

/// <summary>
/// Reusable, content-agnostic official header for Excel reports.
/// The caller MUST configure the final column widths before calling Compose.
/// Do not resize report columns after Compose; pictures depend on their widths.
/// </summary>
public static class OfficialExcelTemplate
{
    private const double OfficialRowHeightPt = 34;
    // The three elements in the right-hand block share ONE horizontal centre.
    private const int OfficialImageMaxWidthPx = 175;
    private const int OfficialImageMaxHeightPx = 32;
    private const int LogoMaxWidthPx = 125;
    private const int LogoMaxHeightPx = 112;
    private const int PictureMarginPx = 6;
    private const int OfficialRightColumnCount = 2; // Three separate A:B rows.
    private const int LogoFirstColumn = 3;             // C
    private const int LogoLastColumn = 5;              // E
    private const int MinOfficialRightWidthPx = 190;
    private const int MinReferencesWidthPx = 200;
    private const double PixelsPerPoint = 96.0 / 72.0;

    // Approximation for Excel character widths at a 7 px maximum digit width.
    // If the workbook's Normal font changes, calibrate this conversion against
    // the installed Excel version. It is not a ClosedXML exact-pixel API.
    private const double MaximumDigitWidthPx = 7;
    private const double CellPaddingPx = 5;

    private static readonly XLColor Black = XLColor.Black;
    private static readonly XLColor Dark = XLColor.FromHtml("#1F2937");

    /// <summary>
    /// Creates an official header with A:B merged separately on each row,
    /// C1:E3 merged into one logo region, and references in F:last column
    /// where room permits. Narrow reports place references below the logo.
    /// Returns the first report-body row.
    /// </summary>
    public static int Compose(
        IXLWorksheet worksheet,
        ReportResult result,
        string reportName,
        int totalColumns,
        int startRow = 1)
    {
        ArgumentNullException.ThrowIfNull(worksheet);
        ArgumentNullException.ThrowIfNull(result);
        ArgumentException.ThrowIfNullOrWhiteSpace(reportName);

        if (totalColumns < 1 || totalColumns > 16384)
            throw new ArgumentOutOfRangeException(nameof(totalColumns));
        if (startRow < 1 || startRow > 1048500)
            throw new ArgumentOutOfRangeException(nameof(startRow));

        worksheet.RightToLeft = true;
        worksheet.ShowGridLines = false;

        // Validate first: a missing image must not produce a successful but
        // incomplete official report.
        string republic = RequireImage(ReportBranding.RepublicHeaderPath, "RepublicHeaderPath");
        string ministry = RequireImage(ReportBranding.MinistryHeaderPath, "MinistryHeaderPath");
        string logo = RequireImage(ReportBranding.LogoPath, "LogoPath");

        var layout = CalculateLayout(worksheet, totalColumns);
        int officialEndRow = startRow + 2;
        for (int r = startRow; r <= officialEndRow; r++)
            worksheet.Row(r).Height = OfficialRowHeightPt;

        // Official right-hand block: three independent merged rows A:B.
        // Keep these merges separate; a vertical merge would place the
        // organization name next to the two wordmarks.
        for (int i = 0; i < 3; i++)
            worksheet.Range(startRow + i, 1, startRow + i,
                OfficialRightColumnCount).Merge();

        var organization = worksheet.Range(
            startRow + 2, 1, startRow + 2, OfficialRightColumnCount);
        organization.FirstCell().Value = ReportBranding.OrganizationName ?? string.Empty;
        StyleOrganization(organization);

        // Merge the COMPLETE emblem area, horizontally C:E and vertically
        // across all three official rows. Do not merge it with A:B or F:last.
        worksheet.Range(startRow, LogoFirstColumn,
            officialEndRow, LogoLastColumn).Merge();

        int row = officialEndRow + 1;

        string[] references =
        [
            $"التاريخ: {result.GeneratedAt:yyyy/MM/dd} م",
            "الرقم:",
            "المرجع:"
        ];

        if (layout.ReferencesStartColumn > 0)
        {
            // F:last is sufficiently wide and does not overlap merged C:E.
            for (int i = 0; i < references.Length; i++)
                WriteReference(worksheet, startRow + i,
                    layout.ReferencesStartColumn, totalColumns, references[i]);
        }
        else
        {
            // With five columns there is no F. Preserve C:E as one logo
            // region and put references on three separate full-width rows.
            foreach (string reference in references)
            {
                WriteReference(worksheet, row, 1, totalColumns, reference);
                worksheet.Row(row).Height = 27;
                row++;
            }
            officialEndRow = row - 1;
        }

        var official = worksheet.Range(startRow, 1, officialEndRow, totalColumns);
        official.Style.Border.OutsideBorder = XLBorderStyleValues.Medium;
        official.Style.Border.OutsideBorderColor = Black;
        official.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

        // Image positions follow A:B (official text) and merged C:E (emblem).
        // ReadPicture switches to Move placement before scaling.
        AddOfficialPicture(worksheet, republic, $"Official_Republic_{startRow}",
            startRow, layout.ColumnWidthsPx, OfficialRightColumnCount,
            OfficialImageMaxWidthPx, OfficialImageMaxHeightPx);
        AddOfficialPicture(worksheet, ministry, $"Official_Ministry_{startRow}",
            startRow + 1, layout.ColumnWidthsPx, OfficialRightColumnCount,
            OfficialImageMaxWidthPx, OfficialImageMaxHeightPx);
        AddCenteredLogo(worksheet, logo, $"Official_Emblem_{startRow}",
            startRow, layout.ColumnWidthsPx);

        worksheet.Row(row).Height = 8;
        row++;

        WriteMetadata(worksheet, result, row, layout.ColumnWidthsPx);
        worksheet.Row(row).Height = 26;
        row++;

        if (!string.IsNullOrWhiteSpace(result.DataWarning))
        {
            var warning = worksheet.Range(row, 1, row, totalColumns);
            warning.Merge();
            warning.FirstCell().Value = result.DataWarning;
            warning.Style.Font.FontName = "Arial";
            warning.Style.Font.FontSize = 9;
            warning.Style.Font.Bold = true;
            warning.Style.Font.FontColor = XLColor.FromHtml("#B45309");
            warning.Style.Fill.BackgroundColor = XLColor.FromHtml("#FFFBEB");
            warning.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
            warning.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            warning.Style.Alignment.WrapText = true;
            worksheet.Row(row).Height = 32;
            row++;
        }

        worksheet.Row(row).Height = 8;
        row++;

        var title = worksheet.Range(row, 1, row, totalColumns);
        title.Merge();
        title.FirstCell().Value = reportName;
        title.Style.Font.FontName = "Arial";
        title.Style.Font.FontSize = 14;
        title.Style.Font.Bold = true;
        title.Style.Font.FontColor = XLColor.White;
        title.Style.Fill.BackgroundColor = Dark;
        title.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        title.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        worksheet.Row(row).Height = 32;
        row++;

        worksheet.Row(row).Height = 8;
        return row + 1;
    }

    private static HeaderLayout CalculateLayout(IXLWorksheet worksheet, int totalColumns)
    {
        if (totalColumns < LogoLastColumn)
            throw new InvalidOperationException(
                "The official header requires at least five columns for merged A:B and C:E.");

        int[] widths = Enumerable.Range(1, totalColumns)
            .Select(c => GetColumnWidthPx(worksheet, c))
            .ToArray();

        int rightWidth = widths.Take(OfficialRightColumnCount).Sum();
        if (rightWidth < MinOfficialRightWidthPx)
            throw new InvalidOperationException(
                $"Merged A:B is {rightWidth}px wide; at least " +
                $"{MinOfficialRightWidthPx}px is needed for the official wordmarks.");

        int logoWidth = widths.Skip(LogoFirstColumn - 1)
            .Take(LogoLastColumn - LogoFirstColumn + 1).Sum();
        if (logoWidth <= 2 * PictureMarginPx)
            throw new InvalidOperationException(
                "Merged C:E is too narrow for the official emblem.");

        // On 7, 8, 10-column reports, references occupy F:last when wide
        // enough. On 5 columns (or a narrow F:last) they get rows below.
        int referencesWidth = widths.Skip(LogoLastColumn).Sum();
        int referencesStart = totalColumns > LogoLastColumn &&
                              referencesWidth >= MinReferencesWidthPx
            ? LogoLastColumn + 1
            : 0;

        return new HeaderLayout(widths, referencesStart);
    }

    private static void StyleOrganization(IXLRange range)
    {
        range.Style.Font.FontName = "Arial";
        range.Style.Font.FontSize = 11;
        range.Style.Font.Bold = true;
        range.Style.Font.FontColor = Black;
        // Align with the centres of the two wordmarks immediately above it.
        range.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        range.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        range.Style.Alignment.WrapText = true;
    }

    private static void WriteReference(
        IXLWorksheet worksheet, int row, int firstColumn,
        int lastColumn, string text)
    {
        var range = worksheet.Range(row, firstColumn, row, lastColumn);
        range.Merge();
        range.FirstCell().Value = text;
        range.Style.Font.FontName = "Arial";
        range.Style.Font.FontSize = 10;
        range.Style.Font.Bold = true;
        range.Style.Font.FontColor = Black;
        range.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
        range.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        // Each reference occupies its own merged row (F:G on 7-column reports).
        // No internal horizontal separators: only the header's outer frame
        // is drawn in Compose after all three reference rows are written.
        range.Style.Alignment.WrapText = false;
        range.Style.Border.TopBorder = XLBorderStyleValues.None;
        range.Style.Border.BottomBorder = XLBorderStyleValues.None;
    }

    private static void WriteMetadata(
        IXLWorksheet worksheet, ReportResult result,
        int row, int[] widths)
    {
        int totalColumns = widths.Length;
        int reportWidth = widths.Sum();
        int prefix = 0;
        int split = 0;
        int bestDistance = int.MaxValue;
        for (int col = 1; col < totalColumns; col++)
        {
            prefix += widths[col - 1];
            int leftWidth = reportWidth - prefix;
            if (prefix < 180 || leftWidth < 180)
                continue;
            int distance = Math.Abs(prefix - reportWidth / 2);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                split = col;
            }
        }

        if (split == 0)
        {
            // A single full-width metadata cell for unusually narrow sheets.
            var cell = worksheet.Range(row, 1, row, totalColumns);
            cell.Merge();
            cell.FirstCell().Value =
                $"العملة: {result.Currency}    |    تاريخ الإنشاء: {result.GeneratedAt:yyyy-MM-dd HH:mm}";
            StyleMetadata(cell, XLAlignmentHorizontalValues.Center);
            return;
        }

        var currency = worksheet.Range(row, 1, row, split);
        currency.Merge();
        currency.FirstCell().Value = $"العملة: {result.Currency}";
        StyleMetadata(currency, XLAlignmentHorizontalValues.Right);

        var generated = worksheet.Range(row, split + 1, row, totalColumns);
        generated.Merge();
        generated.FirstCell().Value = $"تاريخ الإنشاء: {result.GeneratedAt:yyyy-MM-dd HH:mm}";
        StyleMetadata(generated, XLAlignmentHorizontalValues.Left);
    }

    private static void StyleMetadata(IXLRange range, XLAlignmentHorizontalValues alignment)
    {
        range.Style.Font.FontName = "Arial";
        range.Style.Font.FontSize = 9;
        range.Style.Font.FontColor = Dark;
        range.Style.Alignment.Horizontal = alignment;
        range.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        range.Style.Alignment.WrapText = true;
    }

    private static void AddOfficialPicture(
        IXLWorksheet worksheet, string path, string pictureName,
        int row, int[] widths, int groupLastColumn,
        int maximumWidthPx, int maximumHeightPx)
    {
        // All official elements use the identical A:groupLastColumn region.
        int groupWidthPx = widths.Take(groupLastColumn).Sum();
        var picture = ReadPicture(worksheet, path, pictureName, row, 1);
        try
        {
            double scale = CalculateScale(picture,
                Math.Min(maximumWidthPx, groupWidthPx - 2 * PictureMarginPx),
                Math.Min(maximumHeightPx, GetRowHeightPx(worksheet, row) - 2 * PictureMarginPx));
            picture.Scale(scale, relativeToOriginal: true);

            double rightDistance = Math.Max(0, (groupWidthPx - picture.Width) / 2.0);
            var (anchorColumn, x) = HorizontalAnchor(widths, rightDistance);
            int y = Math.Max(0, (GetRowHeightPx(worksheet, row) - picture.Height) / 2);
            picture.MoveTo(worksheet.Cell(row, anchorColumn), x, y);
        }
        catch
        {
            picture.Delete();
            throw;
        }
    }

    private static void AddCenteredLogo(
        IXLWorksheet worksheet, string path, string pictureName,
        int firstRow, int[] widths)
    {
        var picture = ReadPicture(worksheet, path, pictureName,
            firstRow, LogoFirstColumn);
        try
        {
            int groupWidth = widths.Skip(LogoFirstColumn - 1)
                .Take(LogoLastColumn - LogoFirstColumn + 1).Sum();
            int totalHeight = Enumerable.Range(firstRow, 3)
                .Sum(r => GetRowHeightPx(worksheet, r));

            // A slightly larger emblem, constrained strictly to merged C:E.
            double scale = CalculateScale(picture,
                Math.Min(LogoMaxWidthPx, groupWidth - 2 * PictureMarginPx),
                Math.Min(LogoMaxHeightPx, totalHeight - 2 * PictureMarginPx));
            picture.Scale(scale, relativeToOriginal: true);

            // Distances measured from the right edge in this RTL worksheet.
            double rightBlockWidth = widths.Take(LogoFirstColumn - 1).Sum();
            double rightDistance = rightBlockWidth +
                (groupWidth - picture.Width) / 2.0;
            var (anchorColumn, offsetX) = HorizontalAnchor(widths, rightDistance);

            double topDistance = (totalHeight - picture.Height) / 2.0;
            int anchorRow = firstRow;
            int rowCumulative = 0;
            while (anchorRow < firstRow + 2 &&
                   topDistance >= rowCumulative + GetRowHeightPx(worksheet, anchorRow))
            {
                rowCumulative += GetRowHeightPx(worksheet, anchorRow);
                anchorRow++;
            }
            int offsetY = Math.Max(0, (int)Math.Round(topDistance - rowCumulative));

            picture.MoveTo(worksheet.Cell(anchorRow, anchorColumn), offsetX, offsetY);
        }
        catch
        {
            picture.Delete();
            throw;
        }
    }

    // Convert a distance from the RTL sheet's right edge into the appropriate
    // Excel cell anchor and its horizontal pixel offset.
    private static (int Column, int OffsetPx) HorizontalAnchor(
        int[] widths, double rightDistance)
    {
        int column = 1;
        int cumulative = 0;
        while (column < widths.Length &&
               rightDistance >= cumulative + widths[column - 1])
        {
            cumulative += widths[column - 1];
            column++;
        }
        return (column, Math.Max(0, (int)Math.Round(rightDistance - cumulative)));
    }

    private static IXLPicture ReadPicture(
        IXLWorksheet worksheet, string path, string pictureName,
        int row, int column)
    {
        worksheet.Pictures.FirstOrDefault(p =>
            string.Equals(p.Name, pictureName, StringComparison.OrdinalIgnoreCase))?.Delete();

        IXLPicture? picture = null;
        try
        {
            using var stream = new MemoryStream(File.ReadAllBytes(path));
            picture = worksheet.AddPicture(stream, pictureName);
            // Set one-cell Move placement BEFORE Scale, otherwise resizing
            // a MoveAndSize image can throw for some ClosedXML versions.
            picture.MoveTo(worksheet.Cell(row, column));
            return picture;
        }
        catch (Exception ex)
        {
            picture?.Delete();
            throw new InvalidOperationException(
                $"Could not embed official Excel image '{pictureName}' from '{path}'.", ex);
        }
    }

    private static double CalculateScale(IXLPicture picture, int maxWidth, int maxHeight)
    {
        if (picture.OriginalWidth <= 0 || picture.OriginalHeight <= 0 ||
            maxWidth < 1 || maxHeight < 1)
            throw new InvalidOperationException("Invalid image dimensions or available header space.");

        return Math.Min(1.0,
            Math.Min((double)maxWidth / picture.OriginalWidth,
                     (double)maxHeight / picture.OriginalHeight));
    }

    private static string RequireImage(string? path, string propertyName)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new InvalidOperationException(
                $"ReportBranding.{propertyName} is not configured.");
        if (!File.Exists(path))
            throw new FileNotFoundException(
                $"Official Excel image not found (ReportBranding.{propertyName}): {path}", path);
        return path;
    }

    private static int GetColumnWidthPx(IXLWorksheet worksheet, int column)
    {
        double width = worksheet.Column(column).Width;
        double px = width < 1
            ? width * (MaximumDigitWidthPx + CellPaddingPx)
            : width * MaximumDigitWidthPx + CellPaddingPx;
        return Math.Max(1, (int)Math.Floor(px));
    }

    private static int GetRowHeightPx(IXLWorksheet worksheet, int row) =>
        Math.Max(1, (int)Math.Round(worksheet.Row(row).Height * PixelsPerPoint));

    private sealed record HeaderLayout(
        int[] ColumnWidthsPx,
        int ReferencesStartColumn);
}
