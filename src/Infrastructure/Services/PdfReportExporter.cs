
using ERP_Government.Application.Accounting.Reports.Common;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace ERP_Government.Infrastructure.Services;

public class PdfReportExporter : IReportExporter
{
    private static bool _licenseConfigured;

    public static void Configure(string? licenseName)
    {
        if (!Enum.TryParse<LicenseType>(licenseName, ignoreCase: true, out var license))
        {
            throw new InvalidOperationException("QuestPdf:License must be configured as Community, Professional, or Enterprise.");
        }

        QuestPDF.Settings.License = license;
        _licenseConfigured = true;
    }

    private static void EnsureLicenseConfigured()
    {
        if (!_licenseConfigured)
        {
            throw new InvalidOperationException("QuestPdf:License must be configured as Community, Professional, or Enterprise.");
        }
    }

    public Task ExportExcelAsync(ReportResult result, string reportName, Stream outputStream, CancellationToken cancellationToken = default)
    {
        throw new NotImplementedException("Use ExcelReportExporter for Excel export.");
    }

    public Task ExportPdfAsync(ReportResult result, string reportName, Stream outputStream, CancellationToken cancellationToken = default)
    {
        EnsureLicenseConfigured();

        var pageSize = ResolvePageSize(result.PaperSize, result.IsLandscape);

        var document = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(pageSize);
                page.MarginHorizontal(15);
                page.MarginVertical(15);
                page.PageColor("#F5F5F5");
                page.Background().Layers(layers =>
                {
                    layers.PrimaryLayer().Padding(5, Unit.Millimetre)
                        .Border(0.5f, Unit.Millimetre)
                        .BorderColor(Colors.Black);

                    if (ReportBranding.LogoPath is not null)
                    {
                        var watermark = WatermarkHelper.LoadWithTransparency(ReportBranding.LogoPath, 0.08f);
                        layers.Layer().AlignCenter().AlignMiddle()
                            .Height(150).Image(watermark).FitArea();
                    }
                });
                page.ContentFromRightToLeft();
                page.DefaultTextStyle(style => style.FontFamily("Arial").FontSize(10));

                page.Header().Element(header => OfficialPdfTemplate.ComposeOfficialHeader(
                    header,
                    reportName,
                    result.Currency,
                    result.GeneratedAt,
                    result.DataWarning));

                page.Content().PaddingVertical(10).Column(content =>
                {
                    if (result.IsTwoColumnLayout)
                    {
                        content.Item().Row(row =>
                        {
                            row.Spacing(15);

                            // Right Column (Assets)
                            row.RelativeItem().Column(col1 =>
                            {
                                foreach (var section in result.Column1Sections)
                                {
                                    WriteSideSectionPdf(col1, section);
                                }
                                if (!string.IsNullOrWhiteSpace(result.Column1TotalTitle))
                                {
                                    WriteSideTotalPdf(col1, result.Column1TotalTitle, result.Column1Total);
                                }
                            });

                            // Left Column (Liabilities & Equity)
                            row.RelativeItem().Column(col2 =>
                            {
                                foreach (var section in result.Column2Sections)
                                {
                                    WriteSideSectionPdf(col2, section);
                                }
                                if (!string.IsNullOrWhiteSpace(result.Column2TotalTitle))
                                {
                                    WriteSideTotalPdf(col2, result.Column2TotalTitle, result.Column2Total);
                                }
                            });
                        });

                        if (result.IsBalanced.HasValue)
                        {
                            content.Item().PaddingTop(12).AlignCenter().Element(container =>
                            {
                                container
                                    .Background(result.IsBalanced.Value ? "#ECFDF5" : "#FEF2F2")
                                    .Border(1)
                                    .BorderColor(result.IsBalanced.Value ? "#A7F3D0" : "#FCA5A5")
                                    .PaddingHorizontal(16)
                                    .PaddingVertical(6)
                                    .Text(result.IsBalanced.Value ? "✔ الميزانية متوازنة" : "⚠ الميزانية غير متوازنة")
                                    .Bold()
                                    .FontColor(result.IsBalanced.Value ? "#065F46" : "#991B1B");
                            });
                        }
                    }
                    else
                    {
                        foreach (var section in result.Sections)
                        {
                            content.Item().PaddingBottom(6).Text(section.Title)
                                .Bold().FontSize(12).FontColor(Colors.Black);

                            if (!string.IsNullOrWhiteSpace(section.Description))
                            {
                                content.Item().PaddingBottom(4).Text(section.Description)
                                    .FontSize(10).FontColor(Colors.Grey.Darken1);
                            }

                            if (section.ColumnHeaders is not null)
                            {
                                WriteExtendedSection(content, section);
                            }
                            else
                            {
                                WriteLegacySection(content, section);
                            }

                            content.Item().PaddingBottom(16);
                        }
                    }
                });

                page.Footer().Element(OfficialPdfTemplate.ComposeExternalFooter);
            });
        });

        document.GeneratePdf(outputStream);
        return Task.CompletedTask;
    }

    private static void WriteExtendedSection(ColumnDescriptor column, ReportSection section)
    {
        var headers = section.ColumnHeaders!;

        column.Item().Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                columns.RelativeColumn(1.5f);
                columns.RelativeColumn(3f);
                for (int i = 2; i < headers.Count; i++)
                {
                    columns.RelativeColumn(2f);
                }
            });

            table.Header(header =>
            {
                foreach (var headerText in headers)
                {
                    header.Cell().Element(OfficialPdfTemplate.HeaderCellStyle).Text(headerText).Bold();
                }
            });

            foreach (var line in section.Lines)
            {
                table.Cell().Element(OfficialPdfTemplate.CellStyle).Text(line.AccountCode);
                table.Cell().Element(OfficialPdfTemplate.CellStyle).Text(line.AccountName);

                var values = line.Values ?? [];
                foreach (var value in values)
                {
                    table.Cell().Element(OfficialPdfTemplate.NumberCellStyle).Text(value.ToString("N2"));
                }
            }

            if (section.ColumnTotals is not null)
            {
                table.Footer(footer =>
                {
                    footer.Cell().ColumnSpan(2).Element(OfficialPdfTemplate.FooterCellStyle).Text("الإجماليات").Bold();

                    foreach (var total in section.ColumnTotals)
                    {
                        footer.Cell().Element(OfficialPdfTemplate.FooterCellStyle).Text(total.ToString("N2")).Bold();
                    }
                });
            }
        });
    }

    private static void WriteLegacySection(ColumnDescriptor column, ReportSection section)
    {
        column.Item().Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                columns.RelativeColumn(1.5f);
                columns.RelativeColumn(3.5f);
                columns.RelativeColumn(2f);
                columns.RelativeColumn(2f);
                columns.RelativeColumn(2f);
            });

            table.Header(header =>
            {
                header.Cell().Element(OfficialPdfTemplate.HeaderCellStyle).Text("رقم الحساب").Bold();
                header.Cell().Element(OfficialPdfTemplate.HeaderCellStyle).Text("اسم الحساب").Bold();
                header.Cell().Element(OfficialPdfTemplate.HeaderCellStyle).Text("مدين").Bold();
                header.Cell().Element(OfficialPdfTemplate.HeaderCellStyle).Text("دائن").Bold();
                header.Cell().Element(OfficialPdfTemplate.HeaderCellStyle).Text("الرصيد").Bold();
            });

            foreach (var line in section.Lines)
            {
                table.Cell().Element(OfficialPdfTemplate.CellStyle).Text(line.AccountCode);
                table.Cell().Element(OfficialPdfTemplate.CellStyle).Text(line.AccountName);
                table.Cell().Element(OfficialPdfTemplate.NumberCellStyle).Text(line.Debit.ToString("N2"));
                table.Cell().Element(OfficialPdfTemplate.NumberCellStyle).Text(line.Credit.ToString("N2"));
                table.Cell().Element(OfficialPdfTemplate.NumberCellStyle).Text(line.Balance.ToString("N2"));
            }

            var totalDebit = section.Lines.Sum(l => l.Debit);
            var totalCredit = section.Lines.Sum(l => l.Credit);
            var totalBalance = section.Lines.Count == 0
                ? section.Total
                : section.Lines.Sum(l => l.Balance);

            table.Footer(footer =>
            {
                footer.Cell().ColumnSpan(2).Element(OfficialPdfTemplate.FooterCellStyle).Text("الإجمالي").Bold();
                footer.Cell().Element(OfficialPdfTemplate.FooterCellStyle).Text(totalDebit.ToString("N2")).Bold();
                footer.Cell().Element(OfficialPdfTemplate.FooterCellStyle).Text(totalCredit.ToString("N2")).Bold();
                footer.Cell().Element(OfficialPdfTemplate.FooterCellStyle).Text(totalBalance.ToString("N2")).Bold();
            });
        });
    }

    private static void WriteSideSectionPdf(ColumnDescriptor col, ReportSection section)
    {
        col.Item().PaddingBottom(4).Text(section.Title)
            .Bold().FontSize(11).FontColor(Colors.Black);

        col.Item().PaddingBottom(10).Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                columns.RelativeColumn(1.5f);
                columns.RelativeColumn(3.5f);
                columns.RelativeColumn(2.5f);
            });

            table.Header(header =>
            {
                header.Cell().Element(OfficialPdfTemplate.HeaderCellStyle).Text("رقم الحساب").Bold();
                header.Cell().Element(OfficialPdfTemplate.HeaderCellStyle).Text("اسم الحساب").Bold();
                header.Cell().Element(OfficialPdfTemplate.HeaderCellStyle).Text("الرصيد").Bold();
            });

            foreach (var line in section.Lines)
            {
                table.Cell().Element(OfficialPdfTemplate.CellStyle).Text(line.AccountCode);
                table.Cell().Element(OfficialPdfTemplate.CellStyle).Text(line.AccountName);
                table.Cell().Element(OfficialPdfTemplate.NumberCellStyle).Text(line.Balance.ToString("N2"));
            }

            table.Footer(footer =>
            {
                footer.Cell().ColumnSpan(2).Element(OfficialPdfTemplate.FooterCellStyle).Text($"إجمالي {section.Title}").Bold();
                footer.Cell().Element(OfficialPdfTemplate.FooterCellStyle).Text(section.Total.ToString("N2")).Bold();
            });
        });
    }

    private static void WriteSideTotalPdf(ColumnDescriptor col, string title, decimal total)
    {
        col.Item().PaddingBottom(12).Container()
            .Background(Colors.Grey.Lighten3)
            .Border(1)
            .BorderColor(Colors.Grey.Medium)
            .Padding(6)
            .Row(row =>
            {
                row.RelativeItem().Text(title).Bold().FontSize(10);
                row.AutoItem().Text(total.ToString("N2")).Bold().FontSize(10);
            });
    }

    private static PageSize ResolvePageSize(string? pageSizeName, bool isLandscape)
    {
        var baseSize = pageSizeName?.Trim().ToUpperInvariant() switch
        {
            "A3" => PageSizes.A3,
            "A5" => PageSizes.A5,
            "LETTER" => PageSizes.Letter,
            "LEGAL" => PageSizes.Legal,
            _ => PageSizes.A4
        };

        return isLandscape ? baseSize.Landscape() : baseSize.Portrait();
    }
}
