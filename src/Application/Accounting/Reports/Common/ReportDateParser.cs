using System.Globalization;

namespace ERP_Government.Application.Accounting.Reports.Common;

internal static class ReportDateParser
{
    public static bool TryParse(string? value, out DateOnly date) =>
        DateOnly.TryParseExact(
            value,
            "yyyy-MM-dd",
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out date);
}
