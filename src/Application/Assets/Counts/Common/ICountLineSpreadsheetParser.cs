using ERP_Government.Domain.Assets.Enums;

namespace ERP_Government.Application.Assets.Counts.Common;

/// <summary>
/// One spreadsheet row as the importer needs it. The interface stays free of any
/// spreadsheet library so the Application layer has no ClosedXML dependency (T076).
/// </summary>
public record CountLineImportRow(
    int LineNumber,
    string? AssetCode,
    string? UnregisteredDescription,
    string? ObservedSerialNumber,
    int? PhysicalLocationId,
    int? PhysicalEmployeeId,
    int? PhysicalDepartmentId,
    AssetCondition? PhysicalCondition,
    AssetCountFoundState? FoundState,
    string? DiscrepancyNotes,
    byte[]? RowVersion);

/// <summary>
/// Parses the count-line import workbook. Implementations live in Infrastructure and
/// return raw rows; all row validation belongs to the import command (T076).
/// </summary>
public interface ICountLineSpreadsheetParser
{
    IReadOnlyList<CountLineImportRow> Parse(Stream stream);
}

/// <summary>Builds the published import workbook (T079 `GET /lines/import-template`).</summary>
public interface ICountLineSpreadsheetTemplate
{
    byte[] Create();
}

/// <summary>The header labels of the published import template.</summary>
public static class CountLineImportTemplate
{
    public const string LineNumber = "رقم السطر";
    public const string AssetCode = "رمز الأصل";
    public const string UnregisteredDescription = "وصف الموجود غير المسجل";
    public const string ObservedSerialNumber = "الرقم التسلسلي";
    public const string PhysicalLocationId = "الموقع الفعلي";
    public const string PhysicalEmployeeId = "الموظف الفعلي";
    public const string PhysicalDepartmentId = "الإدارة الفعلية";
    public const string PhysicalCondition = "الحالة الفعلية";
    public const string FoundState = "حالة الوجود";
    public const string DiscrepancyNotes = "ملاحظات الفروقات";
    public const string RowVersion = "رقم الإصدار";

    public static readonly string[] Headers =
    [
        LineNumber,
        AssetCode,
        UnregisteredDescription,
        ObservedSerialNumber,
        PhysicalLocationId,
        PhysicalEmployeeId,
        PhysicalDepartmentId,
        PhysicalCondition,
        FoundState,
        DiscrepancyNotes,
        RowVersion
    ];
}
