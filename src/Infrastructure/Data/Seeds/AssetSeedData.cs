using ERP_Government.Domain.Assets.Enums;

namespace ERP_Government.Infrastructure.Data.Seeds;

/// <summary>
/// Asset seed data — 15 asset cards across all statuses.
/// </summary>
/// <remarks>
/// DEP-034: a card holds no financial balance, so the blueprint carries no amount,
/// currency, purchase date, or acquisition type (FR-005, FR-016). It also has no
/// <c>Disposed</c> card: disposal is an operation outcome, not a card status
/// (<c>data-model.md</c> §enum), so AST-000012 is seeded as a live card.
/// FKs resolved by code: Employee EMP-001..005, Location LOC-*, CostCenter CC-*.
/// </remarks>
public static class AssetSeedData
{
    /// <summary>
    /// Assets with FK codes resolved to IDs by the initialiser.
    /// </summary>
    public static IReadOnlyList<AssetBlueprint> Blueprints =>
    [
        // ── Wooden Furniture ───────────────────────────────────────
        new("AST-000001", "ماكتب خشبيه",
            "AG-002-01", nameof(AssetAssetStatus.Draft),
            10, "EMP-001", "LOC-STORE-1", "CC-ADMIN", "F001",
            null, null,
            "AST-TAG-0001", "BAR-000001"),

        new("AST-000002", "طاولة مكتبية",
            "AG-002-01", nameof(AssetAssetStatus.Draft),
            10, "EMP-001", "LOC-STORE-1", "CC-ADMIN", "F001",
            null, null,
            "AST-TAG-0002", "BAR-000002"),

        new("AST-000003", "كرسي دوار",
            "AG-002-01", nameof(AssetAssetStatus.Draft),
            10, "EMP-001", "LOC-STORE-1", "CC-ADMIN", "F001",
            null, null,
            "AST-TAG-0003", "BAR-000003"),

        new("AST-000004", "كرسي عادي",
            "AG-002-01", nameof(AssetAssetStatus.Draft),
            10, "EMP-001", "LOC-STORE-1", "CC-ADMIN", "F001",
            null, null,
            "AST-TAG-0004", "BAR-000004"),

        // ── IT Equipment ───────────────────────────────────────────
        new("AST-000005", "جهاز كمبيوتر مكتبي",
            "AG-004-01", nameof(AssetAssetStatus.Draft),
            5, "EMP-002", "LOC-STORE-1", "CC-FIN", "F001",
            null, null,
            "AST-TAG-0005", "BAR-000005",
            SerialNumber: "PC-DESKTOP-001"),

        new("AST-000006", "شاشة كمبيوتر مكتبي",
            "AG-004-01", nameof(AssetAssetStatus.Draft),
            5, "EMP-002", "LOC-STORE-1", "CC-FIN", "F001",
            null, null,
            "AST-TAG-0006", "BAR-000006",
            SerialNumber: "MON-001"),

        new("AST-000007", "طابعة Epson",
            "AG-004-03", nameof(AssetAssetStatus.Draft),
            4, "EMP-002", "LOC-STORE-1", "CC-FIN", "F001",
            null, null,
            "AST-TAG-0007", "BAR-000007",
            SerialNumber: "EPSON-001"),

        new("AST-000008", "ماوس",
            "AG-004-01", nameof(AssetAssetStatus.Draft),
            5, "EMP-002", "LOC-STORE-1", "CC-FIN", "F001",
            null, null,
            "AST-TAG-0008", "BAR-000008"),

        new("AST-000009", "كيبورد",
            "AG-004-01", nameof(AssetAssetStatus.Draft),
            5, "EMP-002", "LOC-STORE-1", "CC-FIN", "F001",
            null, null,
            "AST-TAG-0009", "BAR-000009"),

        new("AST-000010", "كابلات وتوصيلات",
            "AG-002-02", nameof(AssetAssetStatus.Draft),
            7, "EMP-002", "LOC-STORE-1", "CC-FIN", "F001",
            null, null,
            "AST-TAG-0010", "BAR-000010"),
    ];

    public record AssetBlueprint(
        string Code,
        string Name,
        string GroupCode,
        string Status,
        int UsefulLifeYears,
        string? EmployeeNumber,
        string? LocationCode,
        string CostCenterCode,
        string FundNumber,
        DateOnly? AvailableForUseDate,
        DateOnly? DepreciationStartDate,
        string AssetTag,
        string Barcode,
        string? SerialNumber = null,
        string? Description = null,
        string? Notes = null,
        AssetCondition? Condition = null);
}
