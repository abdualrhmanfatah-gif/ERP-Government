using ClosedXML.Excel;
using ERP_Government.Application.Accounting.Reports.Common;

namespace ERP_Government.Infrastructure.Services;

public class ExcelReportExporter : IReportExporter
{
    private static readonly XLColor HeaderBgColor =
        XLColor.FromHtml("#E5E7EB");

    private static readonly XLColor FooterBgColor =
        XLColor.FromHtml("#F3F4F6");

    private static readonly XLColor BorderColor =
        XLColor.FromHtml("#D1D5DB");

    private static readonly XLColor TextColor =
        XLColor.FromHtml("#111827");

    // =====================================================
    // EXPORT EXCEL
    // =====================================================

   public Task ExportExcelAsync(
    ReportResult result,
    string reportName,
    Stream outputStream,
    CancellationToken cancellationToken = default)
{
    ArgumentNullException.ThrowIfNull(result);
    ArgumentNullException.ThrowIfNull(outputStream);
    ArgumentException.ThrowIfNullOrWhiteSpace(reportName);
    if (!outputStream.CanWrite)
        throw new ArgumentException("The output stream must be writable.", nameof(outputStream));

    cancellationToken.ThrowIfCancellationRequested();

    using var workbook = new XLWorkbook();

    // Excel sheet names must be <= 31 characters and must not contain
    // invalid characters. Keep the full reportName for the visible title.
    var worksheet = workbook.Worksheets.Add(
        XLHelper.CreateSafeSheetName(reportName));

    worksheet.RightToLeft = true;
    worksheet.ShowGridLines = false;

    worksheet.Style.Font.FontName = "Arial";
    worksheet.Style.Font.FontSize = 10;

    worksheet.RowHeight = 22;

    // Determine report width.
    int totalColumns =
        GetReportColumnCount(result);

    // Apply widths before composing the header.
    ConfigureColumns(
        worksheet,
        totalColumns,
        result.IsTwoColumnLayout
    );

    // Apply the shared official template after finalizing data column widths.
    int row = OfficialExcelTemplate.Compose(
        worksheet,
        result,
        reportName,
        totalColumns,
        1
    );

    int rowStart = row;

    // Write report data.
    if (result.IsTwoColumnLayout)
    {
        row = WriteTwoColumnSections(
            worksheet,
            result,
            row,
            cancellationToken
        );
    }
    else
    {
        foreach (var section in result.Sections)
        {
            cancellationToken.ThrowIfCancellationRequested();

            row = WriteSection(
                worksheet,
                section,
                row,
                totalColumns,
                cancellationToken
            );
        }
    }

    // Never reconfigure/autofit columns here: header picture coordinates
    // were calculated using the finalized content widths.

    int lastUsedRow = Math.Max(
        1,
        row - 1
    );

    // Border ONLY the report body. Applying an outer border to the entire
    // sheet would overwrite the medium official header border.
    if (lastUsedRow >= rowStart)
    {
        var bodyRange = worksheet.Range(rowStart, 1, lastUsedRow, totalColumns);
        bodyRange.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        bodyRange.Style.Border.OutsideBorderColor = BorderColor;
    }

    cancellationToken.ThrowIfCancellationRequested();

    workbook.SaveAs(outputStream);

    return Task.CompletedTask;
}

public Task ExportJournalEntriesExcelAsync(
    ReportResult result,
    string reportName,
    Stream outputStream,
    CancellationToken cancellationToken = default)
{
    ArgumentNullException.ThrowIfNull(result);
    ArgumentNullException.ThrowIfNull(outputStream);
    ArgumentException.ThrowIfNullOrWhiteSpace(reportName);
    if (!outputStream.CanWrite)
        throw new ArgumentException("The output stream must be writable.", nameof(outputStream));

    cancellationToken.ThrowIfCancellationRequested();

    if (result.Sections.Count == 0)
        return ExportExcelAsync(result, reportName, outputStream, cancellationToken);

    using var workbook = new XLWorkbook();
    foreach (var section in result.Sections)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var worksheet = workbook.Worksheets.Add(XLHelper.CreateSafeSheetName(section.Title));
        worksheet.Column(1).Width = 18;
        worksheet.Column(2).Width = 21;
        worksheet.Column(3).Width = 21;
        worksheet.Column(4).Width = 22;
        worksheet.Column(5).Width = 22;

        var row = OfficialExcelTemplate.Compose(worksheet, result, reportName, 5, 1);
        worksheet.PageSetup.FitToPages(1, 1);
        worksheet.PageSetup.PageOrientation = XLPageOrientation.Landscape;

        var titleRange = worksheet.Range(row, 1, row, 5);
        titleRange.Merge();
        titleRange.FirstCell().Value = section.Title;
        titleRange.Style.Font.Bold = true;
        titleRange.Style.Font.FontSize = 12;
        titleRange.Style.Font.FontColor = XLColor.FromHtml("#1F4E79");
        titleRange.Style.Fill.BackgroundColor = XLColor.FromHtml("#D9EAF7");
        titleRange.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        titleRange.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        worksheet.Row(row).Height = 30;
        row++;

        if (!string.IsNullOrWhiteSpace(section.Description))
        {
            var descriptionRange = worksheet.Range(row, 1, row, 5);
            descriptionRange.Merge();
            descriptionRange.FirstCell().Value = section.Description;
            descriptionRange.Style.Font.Bold = true;
            descriptionRange.Style.Font.FontSize = 11;
            descriptionRange.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
            descriptionRange.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            descriptionRange.Style.Alignment.WrapText = true;
            worksheet.Row(row).Height = 30;
            row++;
        }

        ApplyJournalEntryHeader(worksheet, row);
        row++;

        foreach (var line in section.Lines)
        {
            cancellationToken.ThrowIfCancellationRequested();

            ApplyDataCell(worksheet.Cell(row, 1), line.AccountCode);
            var accountNameRange = worksheet.Range(row, 2, row, 3);
            accountNameRange.Merge();
            ApplyDataCell(accountNameRange.FirstCell(), line.AccountName);
            accountNameRange.Style.Border.BottomBorder = XLBorderStyleValues.Thin;
            accountNameRange.Style.Border.BottomBorderColor = XLColor.FromHtml("#F3F4F6");
            ApplyNumberCell(worksheet.Cell(row, 4), line.Debit);
            ApplyNumberCell(worksheet.Cell(row, 5), line.Credit);
            worksheet.Row(row).Height = GetRowHeight(line.AccountName);
            row++;
        }

        var totalLabel = worksheet.Range(row, 1, row, 3);
        totalLabel.Merge();
        totalLabel.FirstCell().Value = "إجمالي القيد";
        ApplyFooterRange(totalLabel);
        ApplyFooterNumberCell(worksheet.Cell(row, 4), section.Lines.Sum(line => line.Debit));
        ApplyFooterNumberCell(worksheet.Cell(row, 5), section.Lines.Sum(line => line.Credit));
        worksheet.Row(row).Height = 28;

        worksheet.PageSetup.PrintAreas.Add($"A1:E{row}");
    }

    cancellationToken.ThrowIfCancellationRequested();
    workbook.SaveAs(outputStream);
    return Task.CompletedTask;
}

private static void ApplyJournalEntryHeader(IXLWorksheet worksheet, int row)
{
    var headers = new[] { "رقم الحساب", "اسم الحساب", "", "مدين (منه)", "دائن (إليه)" };
    foreach (var (header, index) in headers.Select((header, index) => (header, index)))
        ApplyHeaderCell(worksheet.Cell(row, index + 1), header);

    worksheet.Range(row, 2, row, 3).Merge();
    var headerRange = worksheet.Range(row, 1, row, 5);
    headerRange.Style.Fill.BackgroundColor = XLColor.FromHtml("#1F3B68");
    headerRange.Style.Font.FontColor = XLColor.White;
    worksheet.Row(row).Height = 30;
}

    // =====================================================
    // COLUMN WIDTHS
    // =====================================================

    // Content schema belongs to the exporter, not the official template.
    private static int GetReportColumnCount(ReportResult result)
    {
        if (result.IsTwoColumnLayout)
            return 7;

        int count = 5;
        foreach (var section in result.Sections)
        {
            if (section.ColumnHeaders is not null)
                count = Math.Max(count, section.ColumnHeaders.Count);

            foreach (var line in section.Lines)
                count = Math.Max(count, 2 + (line.Values?.Count ?? 0));

            if (section.ColumnTotals is not null)
                count = Math.Max(count, 2 + section.ColumnTotals.Count);
        }
        return count;
    }

    private static void ConfigureColumns(
        IXLWorksheet worksheet,
        int totalColumns,
        bool isTwoColumn = false)
    {
        if (isTwoColumn)
        {
            worksheet.Column(1).Width = 16;
            worksheet.Column(2).Width = 32;
            worksheet.Column(3).Width = 18;
            worksheet.Column(4).Width = 4;
            worksheet.Column(5).Width = 16;
            worksheet.Column(6).Width = 32;
            worksheet.Column(7).Width = 18;
            return;
        }

        // Account code
        worksheet.Column(1).Width = 20;

        // Account name
        worksheet.Column(2).Width = 46;

        // Numeric and additional columns
        for (int col = 3; col <= totalColumns; col++)
        {
            worksheet.Column(col).Width = 19;
        }
    }

    // =====================================================
    // WRITE SECTION
    // =====================================================

    private static int WriteSection(
        IXLWorksheet worksheet,
        ReportSection section,
        int row,
        int totalColumns,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // Section title
        var titleRange = worksheet.Range(
            row,
            1,
            row,
            totalColumns
        );

        titleRange.Merge();

        titleRange.FirstCell().Value =
            section.Title;

        titleRange.Style.Font.Bold = true;

        titleRange.Style.Font.FontSize = 12;

        titleRange.Style.Font.FontColor =
            TextColor;

        titleRange.Style.Fill.BackgroundColor =
            HeaderBgColor;

        titleRange.Style.Alignment.Horizontal =
            XLAlignmentHorizontalValues.Right;

        titleRange.Style.Alignment.Vertical =
            XLAlignmentVerticalValues.Center;

        titleRange.Style.Border.BottomBorder =
            XLBorderStyleValues.Medium;

        titleRange.Style.Border.BottomBorderColor =
            BorderColor;

        worksheet.Row(row).Height = 30;

        row++;

        // Optional description
        if (!string.IsNullOrWhiteSpace(
            section.Description))
        {
            var descriptionRange = worksheet.Range(
                row,
                1,
                row,
                totalColumns
            );

            descriptionRange.Merge();

            descriptionRange.FirstCell().Value =
                section.Description;

            descriptionRange.Style.Font.FontSize = 10;

            descriptionRange.Style.Font.FontColor =
                XLColor.FromHtml("#6B7280");

            descriptionRange.Style.Alignment.Horizontal =
                XLAlignmentHorizontalValues.Right;

            descriptionRange.Style.Alignment.Vertical =
                XLAlignmentVerticalValues.Center;

            descriptionRange.Style.Alignment.WrapText =
                true;

            worksheet.Row(row).Height = 26;

            row++;
        }

        // Extended or legacy section.
        row = section.ColumnHeaders is not null
            ? WriteExtendedSection(
                worksheet,
                section,
                row,
                cancellationToken
            )
            : WriteLegacySection(
                worksheet,
                section,
                row,
                cancellationToken
            );

        // Exactly one separation row.
        worksheet.Row(row).Height = 8;

        return row + 1;
    }

    // =====================================================
    // EXTENDED SECTION
    // =====================================================

    private static int WriteExtendedSection(
        IXLWorksheet worksheet,
        ReportSection section,
        int row,
        CancellationToken cancellationToken)
    {
        var headers = section.ColumnHeaders!;

        for (int c = 0; c < headers.Count; c++)
        {
            ApplyHeaderCell(
                worksheet.Cell(row, c + 1),
                headers[c]
            );
        }

        worksheet.Row(row).Height = 30;

        row++;

        foreach (var line in section.Lines)
        {
            cancellationToken.ThrowIfCancellationRequested();

            ApplyDataCell(
                worksheet.Cell(row, 1),
                line.AccountCode
            );

            ApplyDataCell(
                worksheet.Cell(row, 2),
                line.AccountName
            );

            var values = line.Values ?? [];

            for (int c = 0; c < values.Count; c++)
            {
                ApplyNumberCell(
                    worksheet.Cell(row, c + 3),
                    values[c]
                );
            }

            worksheet.Row(row).Height =
                GetRowHeight(line.AccountName);

            row++;
        }

        // Totals
        if (section.ColumnTotals is not null)
        {
            var footerRange = worksheet.Range(
                row,
                1,
                row,
                2
            );

            footerRange.Merge();

            footerRange.FirstCell().Value =
                "الإجماليات";

            ApplyFooterRange(footerRange);

            for (
                int c = 0;
                c < section.ColumnTotals.Count;
                c++
            )
            {
                ApplyFooterNumberCell(
                    worksheet.Cell(row, c + 3),
                    section.ColumnTotals[c]
                );
            }

            worksheet.Row(row).Height = 28;

            row++;
        }

        return row;
    }

    // =====================================================
    // LEGACY SECTION
    // =====================================================

    private static int WriteLegacySection(
        IXLWorksheet worksheet,
        ReportSection section,
        int row,
        CancellationToken cancellationToken)
    {
        string[] headers =
        [
            "رقم الحساب",
            "اسم الحساب",
            "مدين",
            "دائن",
            "الرصيد"
        ];

        for (int c = 0; c < headers.Length; c++)
        {
            ApplyHeaderCell(
                worksheet.Cell(row, c + 1),
                headers[c]
            );
        }

        worksheet.Row(row).Height = 30;

        row++;

        foreach (var line in section.Lines)
        {
            cancellationToken.ThrowIfCancellationRequested();

            ApplyDataCell(
                worksheet.Cell(row, 1),
                line.AccountCode
            );

            ApplyDataCell(
                worksheet.Cell(row, 2),
                line.AccountName
            );

            ApplyNumberCell(
                worksheet.Cell(row, 3),
                line.Debit
            );

            ApplyNumberCell(
                worksheet.Cell(row, 4),
                line.Credit
            );

            ApplyNumberCell(
                worksheet.Cell(row, 5),
                line.Balance
            );

            worksheet.Row(row).Height =
                GetRowHeight(line.AccountName);

            row++;
        }

        decimal totalDebit =
            section.Lines.Sum(x => x.Debit);

        decimal totalCredit =
            section.Lines.Sum(x => x.Credit);

        decimal totalBalance =
            section.Lines.Count == 0
                ? section.Total
                : section.Lines.Sum(x => x.Balance);

        var footerRange = worksheet.Range(
            row,
            1,
            row,
            2
        );

        footerRange.Merge();

        footerRange.FirstCell().Value =
            "الإجمالي";

        ApplyFooterRange(footerRange);

        ApplyFooterNumberCell(
            worksheet.Cell(row, 3),
            totalDebit
        );

        ApplyFooterNumberCell(
            worksheet.Cell(row, 4),
            totalCredit
        );

        ApplyFooterNumberCell(
            worksheet.Cell(row, 5),
            totalBalance
        );

        worksheet.Row(row).Height = 28;

        return row + 1;
    }

    // =====================================================
    // HEADER CELL
    // =====================================================

    private static void ApplyHeaderCell(
        IXLCell cell,
        string value)
    {
        cell.Value = value;

        cell.Style.Font.Bold = true;

        cell.Style.Font.FontSize = 10;

        cell.Style.Font.FontColor =
            TextColor;

        cell.Style.Fill.BackgroundColor =
            HeaderBgColor;

        cell.Style.Alignment.Horizontal =
            XLAlignmentHorizontalValues.Center;

        cell.Style.Alignment.Vertical =
            XLAlignmentVerticalValues.Center;

        cell.Style.Border.BottomBorder =
            XLBorderStyleValues.Medium;

        cell.Style.Border.BottomBorderColor =
            BorderColor;
    }

    // =====================================================
    // DATA CELL
    // =====================================================

    private static void ApplyDataCell(
        IXLCell cell,
        string value)
    {
        cell.Value = value;

        cell.Style.Font.FontSize = 10;

        cell.Style.Alignment.Horizontal =
            XLAlignmentHorizontalValues.Right;

        cell.Style.Alignment.Vertical =
            XLAlignmentVerticalValues.Center;

        cell.Style.Alignment.WrapText = true;

        cell.Style.Border.BottomBorder =
            XLBorderStyleValues.Thin;

        cell.Style.Border.BottomBorderColor =
            XLColor.FromHtml("#F3F4F6");
    }

    // =====================================================
    // NUMBER CELL
    // =====================================================

    private static void ApplyNumberCell(
        IXLCell cell,
        decimal value)
    {
        cell.Value = value;

        cell.Style.Font.FontSize = 10;

        cell.Style.NumberFormat.Format =
            "#,##0.00";

        cell.Style.Alignment.Horizontal =
            XLAlignmentHorizontalValues.Right;

        cell.Style.Alignment.Vertical =
            XLAlignmentVerticalValues.Center;

        cell.Style.Border.BottomBorder =
            XLBorderStyleValues.Thin;

        cell.Style.Border.BottomBorderColor =
            XLColor.FromHtml("#F3F4F6");
    }

    // =====================================================
    // FOOTER RANGE
    // =====================================================

    private static void ApplyFooterRange(
        IXLRange range)
    {
        range.Style.Font.Bold = true;

        range.Style.Font.FontSize = 10;

        range.Style.Fill.BackgroundColor =
            FooterBgColor;

        range.Style.Alignment.Horizontal =
            XLAlignmentHorizontalValues.Right;

        range.Style.Alignment.Vertical =
            XLAlignmentVerticalValues.Center;

        range.Style.Border.TopBorder =
            XLBorderStyleValues.Thin;

        range.Style.Border.TopBorderColor =
            BorderColor;

        range.Style.Border.BottomBorder =
            XLBorderStyleValues.Medium;

        range.Style.Border.BottomBorderColor =
            BorderColor;
    }

    // =====================================================
    // FOOTER NUMBER
    // =====================================================

    private static void ApplyFooterNumberCell(
        IXLCell cell,
        decimal value)
    {
        cell.Value = value;

        cell.Style.Font.Bold = true;

        cell.Style.Font.FontSize = 10;

        cell.Style.NumberFormat.Format =
            "#,##0.00";

        cell.Style.Fill.BackgroundColor =
            FooterBgColor;

        cell.Style.Alignment.Horizontal =
            XLAlignmentHorizontalValues.Right;

        cell.Style.Alignment.Vertical =
            XLAlignmentVerticalValues.Center;

        cell.Style.Border.TopBorder =
            XLBorderStyleValues.Thin;

        cell.Style.Border.TopBorderColor =
            BorderColor;

        cell.Style.Border.BottomBorder =
            XLBorderStyleValues.Medium;

        cell.Style.Border.BottomBorderColor =
            BorderColor;
    }

    // =====================================================
    // ROW HEIGHT
    // =====================================================

    private static double GetRowHeight(
        string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return 22;

        return text.Length > 65
            ? 38
            : 22;
    }

    // A shared row may contain entries from both halves of the balance
    // sheet. Updating its height must never truncate the other half.
    private static void EnsureMinimumRowHeight(
        IXLWorksheet worksheet,
        int row,
        double height)
    {
        var excelRow = worksheet.Row(row);
        if (excelRow.Height < height)
            excelRow.Height = height;
    }

    // Two-column report names occupy a 32-character-width column (B or F),
    // rather than the 46-character column of a normal report.
    private static double GetSideRowHeight(string? accountName)
    {
        int length = accountName?.Length ?? 0;
        return length > 64 ? 54 : length > 32 ? 38 : 22;
    }

    // =====================================================
    // TWO COLUMN WRITER
    // =====================================================

    private static int WriteTwoColumnSections(
        IXLWorksheet worksheet,
        ReportResult result,
        int startRow,
        CancellationToken cancellationToken)
    {
        int col1Row = startRow;
        int col2Row = startRow;

        // Column 1 Side (Right in RTL: Assets)
        foreach (var section in result.Column1Sections)
        {
            cancellationToken.ThrowIfCancellationRequested();
            col1Row = WriteSideSection(worksheet, section, col1Row, startCol: 1,
                cancellationToken: cancellationToken);
        }
        if (!string.IsNullOrWhiteSpace(result.Column1TotalTitle))
        {
            col1Row = WriteSideTotal(worksheet, result.Column1TotalTitle, result.Column1Total, col1Row, startCol: 1);
        }

        // Column 2 Side (Left in RTL: Liabilities & Equity)
        foreach (var section in result.Column2Sections)
        {
            cancellationToken.ThrowIfCancellationRequested();
            col2Row = WriteSideSection(worksheet, section, col2Row, startCol: 5,
                cancellationToken: cancellationToken);
        }
        if (!string.IsNullOrWhiteSpace(result.Column2TotalTitle))
        {
            col2Row = WriteSideTotal(worksheet, result.Column2TotalTitle, result.Column2Total, col2Row, startCol: 5);
        }

        int maxRow = Math.Max(col1Row, col2Row);

        if (result.IsBalanced.HasValue)
        {
            maxRow++;
            var statusRange = worksheet.Range(maxRow, 1, maxRow, 7);
            statusRange.Merge();
            statusRange.Value = result.IsBalanced.Value ? "✔ الميزانية متوازنة" : "⚠ الميزانية غير متوازنة";
            statusRange.Style.Font.Bold = true;
            statusRange.Style.Font.FontSize = 11;
            statusRange.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            statusRange.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            statusRange.Style.Fill.BackgroundColor = result.IsBalanced.Value ? XLColor.FromHtml("#ECFDF5") : XLColor.FromHtml("#FEF2F2");
            statusRange.Style.Font.FontColor = result.IsBalanced.Value ? XLColor.FromHtml("#065F46") : XLColor.FromHtml("#991B1B");
            statusRange.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            statusRange.Style.Border.OutsideBorderColor = result.IsBalanced.Value ? XLColor.FromHtml("#A7F3D0") : XLColor.FromHtml("#FCA5A5");
            worksheet.Row(maxRow).Height = 28;
            maxRow++;
        }

        return maxRow;
    }

    private static int WriteSideSection(
        IXLWorksheet worksheet,
        ReportSection section,
        int row,
        int startCol,
        CancellationToken cancellationToken)
    {
        int endCol = startCol + 2;

        // Section Title
        var titleRange = worksheet.Range(row, startCol, row, endCol);
        titleRange.Merge();
        titleRange.Value = section.Title;
        titleRange.Style.Font.Bold = true;
        titleRange.Style.Font.FontSize = 11;
        titleRange.Style.Font.FontColor = TextColor;
        titleRange.Style.Fill.BackgroundColor = HeaderBgColor;
        titleRange.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
        titleRange.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        titleRange.Style.Border.BottomBorder = XLBorderStyleValues.Medium;
        titleRange.Style.Border.BottomBorderColor = BorderColor;
        EnsureMinimumRowHeight(worksheet, row, 26);
        row++;

        // Table Column Headers
        worksheet.Cell(row, startCol).Value = "رقم الحساب";
        worksheet.Cell(row, startCol + 1).Value = "اسم الحساب";
        worksheet.Cell(row, startCol + 2).Value = "الرصيد";

        var headerRange = worksheet.Range(row, startCol, row, endCol);
        headerRange.Style.Font.Bold = true;
        headerRange.Style.Font.FontSize = 9;
        headerRange.Style.Fill.BackgroundColor = XLColor.FromHtml("#F3F4F6");
        headerRange.Style.Border.BottomBorder = XLBorderStyleValues.Thin;
        headerRange.Style.Border.BottomBorderColor = BorderColor;
        worksheet.Cell(row, startCol).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        worksheet.Cell(row, startCol + 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
        worksheet.Cell(row, startCol + 2).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
        EnsureMinimumRowHeight(worksheet, row, 22);
        row++;

        // Lines
        foreach (var line in section.Lines)
        {
            cancellationToken.ThrowIfCancellationRequested();

            worksheet.Cell(row, startCol).Value = line.AccountCode;
            worksheet.Cell(row, startCol + 1).Value = line.AccountName;
            worksheet.Cell(row, startCol + 2).Value = line.Balance;

            worksheet.Cell(row, startCol).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            worksheet.Cell(row, startCol).Style.Font.FontName = "Calibri";
            var accountNameCell = worksheet.Cell(row, startCol + 1);
            accountNameCell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
            accountNameCell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            accountNameCell.Style.Alignment.WrapText = true;

            var valCell = worksheet.Cell(row, startCol + 2);
            valCell.Style.NumberFormat.Format = "#,##0.00;(#,##0.00);\"-\"";
            valCell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;

            var lineRange = worksheet.Range(row, startCol, row, endCol);
            lineRange.Style.Border.BottomBorder = XLBorderStyleValues.Thin;
            lineRange.Style.Border.BottomBorderColor = XLColor.FromHtml("#E5E7EB");
            // Both sides share Excel rows: never shrink a row after the
            // opposite side has required a taller height for wrapped text.
            EnsureMinimumRowHeight(worksheet, row, GetSideRowHeight(line.AccountName));
            row++;
        }

        // Section Subtotal
        var totalNameRange = worksheet.Range(row, startCol, row, startCol + 1);
        totalNameRange.Merge();
        totalNameRange.Value = $"إجمالي {section.Title}";
        totalNameRange.Style.Font.Bold = true;
        totalNameRange.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;

        var totalValCell = worksheet.Cell(row, endCol);
        totalValCell.Value = section.Total;
        totalValCell.Style.Font.Bold = true;
        totalValCell.Style.NumberFormat.Format = "#,##0.00;(#,##0.00);\"-\"";
        totalValCell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;

        var secTotalRange = worksheet.Range(row, startCol, row, endCol);
        secTotalRange.Style.Fill.BackgroundColor = XLColor.FromHtml("#F9FAFB");
        secTotalRange.Style.Border.TopBorder = XLBorderStyleValues.Thin;
        secTotalRange.Style.Border.BottomBorder = XLBorderStyleValues.Double;
        secTotalRange.Style.Border.BottomBorderColor = BorderColor;
        EnsureMinimumRowHeight(worksheet, row, 22);
        row++;

        row++; // Gap row
        return row;
    }

    private static int WriteSideTotal(
        IXLWorksheet worksheet,
        string title,
        decimal value,
        int row,
        int startCol)
    {
        int endCol = startCol + 2;
        var nameRange = worksheet.Range(row, startCol, row, startCol + 1);
        nameRange.Merge();
        nameRange.Value = title;
        nameRange.Style.Font.Bold = true;
        nameRange.Style.Font.FontSize = 11;
        nameRange.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;

        var valCell = worksheet.Cell(row, endCol);
        valCell.Value = value;
        valCell.Style.Font.Bold = true;
        valCell.Style.Font.FontSize = 11;
        valCell.Style.NumberFormat.Format = "#,##0.00;(#,##0.00);\"-\"";
        valCell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;

        var range = worksheet.Range(row, startCol, row, endCol);
        range.Style.Fill.BackgroundColor = XLColor.FromHtml("#E5E7EB");
        range.Style.Border.OutsideBorder = XLBorderStyleValues.Medium;
        range.Style.Border.OutsideBorderColor = XLColor.FromHtml("#9CA3AF");
        EnsureMinimumRowHeight(worksheet, row, 26);
        row++;
        return row;
    }

    // =====================================================
    // PDF
    // =====================================================

    public Task ExportPdfAsync(
        ReportResult result,
        string reportName,
        Stream outputStream,
        CancellationToken cancellationToken = default)
    {
        throw new NotImplementedException(
            "Use PdfReportExporter for PDF export."
        );
    }
}
