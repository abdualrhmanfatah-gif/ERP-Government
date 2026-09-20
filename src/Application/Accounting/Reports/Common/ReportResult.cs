namespace ERP_Government.Application.Accounting.Reports.Common;

public class ReportResult
{
    public string Currency { get; init; } = string.Empty;

    public DateTimeOffset GeneratedAt { get; init; }

    public int TotalLines { get; init; }

    /// <summary>
    /// Optional partial-data warning rendered in the export header (RC-4),
    /// e.g. "بيانات جزئية" when the report range includes the currently open fiscal period.
    /// </summary>
    public string? DataWarning { get; init; }

    /// <summary>
    /// Optional paper size format for export e.g. "A4", "A3", "A5", "Letter", "Legal".
    /// Defaults to "A4" if null.
    /// </summary>
    public string? PaperSize { get; init; }

    /// <summary>
    /// Optional page orientation. Defaults to true (Landscape).
    /// </summary>
    public bool IsLandscape { get; init; } = true;

    public List<ReportSection> Sections { get; init; } = [];

    /// <summary>
    /// Indicates whether the report should be rendered in a side-by-side two-column layout (e.g. Balance Sheet).
    /// </summary>
    public bool IsTwoColumnLayout { get; init; }

    public List<ReportSection> Column1Sections { get; init; } = [];

    public List<ReportSection> Column2Sections { get; init; } = [];

    public string? Column1TotalTitle { get; init; }

    public decimal Column1Total { get; init; }

    public string? Column2TotalTitle { get; init; }

    public decimal Column2Total { get; init; }

    public bool? IsBalanced { get; init; }
}
