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
    private const int LogoLastColumn = 5;              // E (standard layout)
    private const int CompactLogoLastColumn = 4;       // D (five-column layout)
    private const int CompactReferencesColumn = 5;     // E (five-column layout)
    private const int MinOfficialRightWidthPx = 190;
    private const int MinReferencesWidthPx = 200;
    private const int MinCompactReferencesWidthPx = 145;
    private const int MinCompactLogoWidthPx = 130;
    private const double PixelsPerPoint = 96.0 / 72.0;

    // Approximation for Excel character widths at a 7 px maximum digit width.
    // If the workbook's Normal font changes, calibrate this conversion against
    // the installed Excel version. It is not a ClosedXML exact-pixel API.
    private const double MaximumDigitWidthPx = 7;
    private const double CellPaddingPx = 5;

    private static readonly XLColor Black = XLColor.Black;
    private static readonly XLColor Dark = XLColor.FromHtml("#1F2937");
    private static readonly XLColor BorderGray = XLColor.FromHtml("#9CA3AF");
    private static readonly XLColor LightFill = XLColor.FromHtml("#F9FAFB");

    /// <summary>
    /// Creates an official header with a stable three-part layout.
    /// Five-column reports use A:B for official text, C:D for the emblem,
    /// and E for references. Wider reports use C:E for the emblem and F:last
    /// for references when sufficient width is available.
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
        ConfigurePrintLayout(worksheet);

        // Validate first: a missing image must not produce a successful but
        // incomplete official report.
        string republic = RequireImage(ReportBranding.RepublicHeaderPath, "RepublicHeaderPath");
        string ministry = RequireImage(ReportBranding.MinistryHeaderPath, "MinistryHeaderPath");
        string logo = RequireImage(ReportBranding.LogoPath, "LogoPath");

        var layout = CalculateLayout(worksheet, totalColumns);
        int officialEndRow = startRow + 2;
        for (int r = startRow; r <= officialEndRow; r++)
            worksheet.Row(r).Height = OfficialRowHeightPt;
        worksheet.Row(officialEndRow).Height = 38;

        // Official right-hand block: three independent merged rows A:B.
        for (int i = 0; i < 3; i++)
            worksheet.Range(startRow + i, 1, startRow + i,
                OfficialRightColumnCount).Merge();

        var organization = worksheet.Range(
            startRow + 2, 1, startRow + 2, OfficialRightColumnCount);
        organization.FirstCell().Value = ReportBranding.OrganizationName ?? string.Empty;
        StyleOrganization(organization);

        // The emblem occupies only the columns assigned by CalculateLayout.
        worksheet.Range(startRow, LogoFirstColumn,
            officialEndRow, layout.LogoLastColumn).Merge();

        var references = new (string Label, string Value)[]
        {
            ("التاريخ:", $"{result.GeneratedAt:yyyy/MM/dd} م"),
            ("الرقم:", string.Empty),
            ("المرجع:", string.Empty)
        };

        int row = officialEndRow + 1;
        if (layout.ReferencesStartColumn > 0)
        {
            // References sit beside the emblem: E for five-column reports,
            // or F:last for wider reports. They no longer create extra rows.
            for (int i = 0; i < references.Length; i++)
            {
                string value = string.IsNullOrWhiteSpace(references[i].Value)
                    ? $"{references[i].Label} __________________"
                    : $"{references[i].Label} {references[i].Value}";
                WriteReference(worksheet, startRow + i,
                    layout.ReferencesStartColumn, layout.ReferencesEndColumn, value);
            }
        }
        else
        {
            // If the side reference area is too narrow, place each label and
            // its writing area in separate cells below the official block.
            foreach (var reference in references)
            {
                WriteFallbackReference(worksheet, row, totalColumns,
                    reference.Label, reference.Value);
                worksheet.Row(row).Height = 24;
                row++;
            }
            officialEndRow = row - 1;
        }

        StyleHeaderBorders(worksheet, startRow, officialEndRow,
            layout, totalColumns);

        // Images are anchored to the same regions used by the cell layout.
        AddOfficialPicture(worksheet, republic, $"Official_Republic_{startRow}",
            startRow, layout.ColumnWidthsPx, OfficialRightColumnCount,
            OfficialImageMaxWidthPx, OfficialImageMaxHeightPx);
        AddOfficialPicture(worksheet, ministry, $"Official_Ministry_{startRow}",
            startRow + 1, layout.ColumnWidthsPx, OfficialRightColumnCount,
            OfficialImageMaxWidthPx, OfficialImageMaxHeightPx);
        AddCenteredLogo(worksheet, logo, $"Official_Emblem_{startRow}",
            startRow, layout.ColumnWidthsPx, layout.LogoLastColumn);

        worksheet.Row(row).Height = 8;
        row++;

        WriteMetadata(worksheet, result, row, totalColumns);
        worksheet.Row(row).Height = 22;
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
            worksheet.Row(row).Height = EstimateWrappedRowHeight(
                result.DataWarning, layout.ColumnWidthsPx.Sum(), 32, 72);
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
                "The official header requires at least five columns for merged A:B and the emblem area.");

        int[] widths = Enumerable.Range(1, totalColumns)
            .Select(c => GetColumnWidthPx(worksheet, c))
            .ToArray();

        int rightWidth = widths.Take(OfficialRightColumnCount).Sum();
        if (rightWidth < MinOfficialRightWidthPx)
            throw new InvalidOperationException(
                $"Merged A:B is {rightWidth}px wide; at least " +
                $"{MinOfficialRightWidthPx}px is needed for the official wordmarks.");

        int logoLastColumn = LogoLastColumn;
        int referencesStart = 0;
        int referencesEnd = 0;

        if (totalColumns == 5)
        {
            // A:B = official marks/text, C:D = emblem, E = references.
            // This compact arrangement prevents three full-width rows from
            // being appended under the emblem in the common five-column case.
            int compactLogoWidth = widths.Skip(LogoFirstColumn - 1)
                .Take(CompactLogoLastColumn - LogoFirstColumn + 1).Sum();
            int compactReferencesWidth = widths[CompactReferencesColumn - 1];

            if (compactLogoWidth >= MinCompactLogoWidthPx &&
                compactReferencesWidth >= MinCompactReferencesWidthPx)
            {
                logoLastColumn = CompactLogoLastColumn;
                referencesStart = CompactReferencesColumn;
                referencesEnd = CompactReferencesColumn;
            }
        }
        else
        {
            int referencesWidth = widths.Skip(LogoLastColumn).Sum();
            if (totalColumns > LogoLastColumn && referencesWidth >= MinReferencesWidthPx)
            {
                referencesStart = LogoLastColumn + 1;
                referencesEnd = totalColumns;
            }
        }

        int logoWidth = widths.Skip(LogoFirstColumn - 1)
            .Take(logoLastColumn - LogoFirstColumn + 1).Sum();
        if (logoWidth <= 2 * PictureMarginPx)
            throw new InvalidOperationException(
                "The allocated emblem area is too narrow for the official emblem.");

        return new HeaderLayout(widths, logoLastColumn,
            referencesStart, referencesEnd);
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
        range.Style.Font.FontSize = 9;
        range.Style.Font.Bold = true;
        range.Style.Font.FontColor = Black;
        range.Style.Fill.BackgroundColor = LightFill;
        range.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
        range.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        range.Style.Alignment.WrapText = false;
        range.Style.Border.BottomBorder = XLBorderStyleValues.Hair;
        range.Style.Border.BottomBorderColor = BorderGray;
    }

    private static void WriteFallbackReference(
        IXLWorksheet worksheet, int row, int totalColumns,
        string label, string value)
    {
        var labelRange = worksheet.Range(row, 1, row, OfficialRightColumnCount);
        labelRange.Merge();
        labelRange.FirstCell().Value = label;
        StyleReferenceCell(labelRange, XLAlignmentHorizontalValues.Right);

        var valueRange = worksheet.Range(row, OfficialRightColumnCount + 1,
            row, totalColumns);
        valueRange.Merge();
        valueRange.FirstCell().Value = value;
        StyleReferenceCell(valueRange, XLAlignmentHorizontalValues.Right);
        valueRange.Style.Border.BottomBorder = XLBorderStyleValues.Thin;
        valueRange.Style.Border.BottomBorderColor = BorderGray;
    }

    private static void StyleReferenceCell(
        IXLRange range, XLAlignmentHorizontalValues alignment)
    {
        range.Style.Font.FontName = "Arial";
        range.Style.Font.FontSize = 10;
        range.Style.Font.Bold = true;
        range.Style.Font.FontColor = Black;
        range.Style.Alignment.Horizontal = alignment;
        range.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        range.Style.Alignment.WrapText = false;
    }

    private static void StyleHeaderBorders(
        IXLWorksheet worksheet, int firstRow, int lastRow,
        HeaderLayout layout, int totalColumns)
    {
        if (layout.ReferencesStartColumn > 0)
        {
            var officialText = worksheet.Range(firstRow, 1, firstRow + 2,
                OfficialRightColumnCount);
            var emblem = worksheet.Range(firstRow, LogoFirstColumn,
                firstRow + 2, layout.LogoLastColumn);
            var references = worksheet.Range(firstRow, layout.ReferencesStartColumn,
                firstRow + 2, layout.ReferencesEndColumn);

            ApplySectionBorder(officialText);
            ApplySectionBorder(emblem);
            ApplySectionBorder(references);
            return;
        }

        var completeHeader = worksheet.Range(firstRow, 1, lastRow, totalColumns);
        completeHeader.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        completeHeader.Style.Border.OutsideBorderColor = BorderGray;
    }

    private static void ApplySectionBorder(IXLRange range)
    {
        range.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        range.Style.Border.OutsideBorderColor = BorderGray;
    }

    private static void WriteMetadata(
        IXLWorksheet worksheet, ReportResult result, int row, int totalColumns)
    {
        // The calendar date is shown in the reference area. Keep only the
        // creation time here so the same date is not repeated.
        var currency = worksheet.Range(row, 1, row, totalColumns);
        currency.Merge();
        currency.FirstCell().Value =
            $"العملة: {result.Currency}    |    وقت الإنشاء: {result.GeneratedAt:HH:mm}";
        StyleMetadata(currency, XLAlignmentHorizontalValues.Right);
        currency.Style.Fill.BackgroundColor = LightFill;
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

    private static void ConfigurePrintLayout(IXLWorksheet worksheet)
    {
        // Fit horizontally to one page but allow as many vertical pages as
        // the report needs. Do not force portrait/landscape or define a print
        // area here: the caller owns report orientation and final data extent.
        worksheet.PageSetup.FitToPages(1, 0);
        worksheet.PageSetup.CenterHorizontally = true;
        worksheet.PageSetup.CenterVertically = false;
        worksheet.PageSetup.ShowGridlines = false;
        worksheet.PageSetup.ShowRowAndColumnHeadings = false;
        worksheet.PageSetup.Margins.Top = 0.35;
        worksheet.PageSetup.Margins.Bottom = 0.35;
        worksheet.PageSetup.Margins.Left = 0.30;
        worksheet.PageSetup.Margins.Right = 0.30;
        worksheet.PageSetup.Margins.Header = 0.15;
        worksheet.PageSetup.Margins.Footer = 0.15;
    }

    private static double EstimateWrappedRowHeight(
        string text, int availableWidthPx, double minimumHeightPt, double maximumHeightPt)
    {
        // Conservative estimate to reduce clipping for long Arabic warnings.
        // Excel remains responsible for the final font metrics and wrapping.
        int estimatedCharactersPerLine = Math.Max(24, availableWidthPx / 7);
        int lineCount = Math.Max(1,
            (int)Math.Ceiling(text.Length / (double)estimatedCharactersPerLine));
        double estimatedHeight = 10 + lineCount * 14;
        return Math.Clamp(estimatedHeight, minimumHeightPt, maximumHeightPt);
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
        int firstRow, int[] widths, int logoLastColumn)
    {
        var picture = ReadPicture(worksheet, path, pictureName,
            firstRow, LogoFirstColumn);
        try
        {
            int groupWidth = widths.Skip(LogoFirstColumn - 1)
                .Take(logoLastColumn - LogoFirstColumn + 1).Sum();
            int totalHeight = Enumerable.Range(firstRow, 3)
                .Sum(r => GetRowHeightPx(worksheet, r));

            // Keep the emblem inside the dynamically allocated logo region.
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
        int LogoLastColumn,
        int ReferencesStartColumn,
        int ReferencesEndColumn);
}
