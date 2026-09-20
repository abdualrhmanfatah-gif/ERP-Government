using ERP_Government.Domain.Budgeting.Entities;
using ERP_Government.Domain.Budgeting.Enums;

namespace ERP_Government.Infrastructure.Data.Seeds;

/// <summary>
/// Budget + BudgetItem seed data — 2 budgets with hierarchical items.
/// FundId/BudgetTypeId/FiscalYearId set after insert via code lookup.
/// </summary>
public static class BudgetSeedData
{
    public static List<Budget> GetBudgets() =>
    [
        new()
        {
            BudgetNumber = "BUD-2026-001",
            BudgetName = "موازنة المرتبات والأجور 2026",
            Status = BudgetStatus.Draft,
            AllowOverrun = false,
            EffectiveFrom = new DateOnly(2026, 1, 1),
            EffectiveTo = new DateOnly(2026, 12, 31),
            Description = "موازنة التسيير للسنة المالية 2026",
        },
        new()
        {
            BudgetNumber = "BUD-2026-002",
            BudgetName = "موازنة الاستثمارات 2026",
            Status = BudgetStatus.Draft,
            AllowOverrun = false,
            EffectiveFrom = new DateOnly(2026, 1, 1),
            EffectiveTo = new DateOnly(2026, 12, 31),
            Description = "موازنة المشاريع الاستثمارية 2026",
        },
    ];

    public static List<BudgetItem> GetBudgetItems() =>
    [
        // Budget 1
        new() { ItemCode = "1000", ItemName = "المرتبات الأساسية", IsActive = true },
        new() { ItemCode = "2000", ItemName = "البدلات والمنح", IsActive = true },
        new() { ItemCode = "3000", ItemName = "العمليات التشغيلية", IsActive = true },

        // Level 2
        new() { ItemCode = "1100", ItemName = "مرتبات الموظفين الدائمين", IsActive = true },
        new() { ItemCode = "1200", ItemName = "مرتبات الموظفين المؤقتين", IsActive = true },

        new() { ItemCode = "2100", ItemName = "بدلات سكن", IsActive = true },
        new() { ItemCode = "2200", ItemName = "بدلات نقل", IsActive = true },
        new() { ItemCode = "2300", ItemName = "مكافآت نهاية الخدمة", IsActive = true },

        new() { ItemCode = "3100", ItemName = "الوقود والصيانة", IsActive = true },
        new() { ItemCode = "3200", ItemName = "الكتب والمطبوعات", IsActive = true },
        new() { ItemCode = "3300", ItemName = "الإيجارات", IsActive = true },

        // Level 3
        new() { ItemCode = "1110", ItemName = "رواتب الإدارة العليا", IsActive = true },
        new() { ItemCode = "1120", ItemName = "رواتب الموظفين الفنيين", IsActive = true },
        new() { ItemCode = "3110", ItemName = "وقود المركبات", IsActive = true },
        new() { ItemCode = "3120", ItemName = "صيانة المباني", IsActive = true },

        // Budget 2
        new() { ItemCode = "INV-1000", ItemName = "مشاريع البنية التحتية", IsActive = true },
        new() { ItemCode = "INV-2000", ItemName = "تجهيز المكاتب", IsActive = true },
        new() { ItemCode = "INV-3000", ItemName = "الأنظمة التقنية", IsActive = true },

        new() { ItemCode = "INV-1100", ItemName = "مشروع تجديد المبنى الإداري", IsActive = true },
        new() { ItemCode = "INV-1200", ItemName = "مشروع إنشاء قاعة مؤتمرات", IsActive = true },
        new() { ItemCode = "INV-2100", ItemName = "شراء أثاث مكتبي", IsActive = true },
        new() { ItemCode = "INV-3100", ItemName = "شراء حواسيب وأجهزة", IsActive = true },
        new() { ItemCode = "INV-3200", ItemName = "شبكة الإنترنت والاتصالات", IsActive = true },
    ];

    public static Dictionary<string, string> GetAccountMapping() =>
        new()
        {
            // Budget 1
            ["1100"] = "3111",
            ["1200"] = "3111",
            ["2100"] = "3124",
            ["2200"] = "32252",
            ["2300"] = "3141",
            ["3100"] = "3212",
            ["3200"] = "3215",
            ["3300"] = "35136",
            ["1110"] = "3111",
            ["1120"] = "3111",
            ["3110"] = "32122",
            ["3120"] = "32211",
            // Budget 2
            ["INV-1000"] = "1222",
            ["INV-2000"] = "115",
            ["INV-3000"] = "1161",
            ["INV-1100"] = "12221",
            ["INV-1200"] = "12222",
            ["INV-2100"] = "1151",
            ["INV-3100"] = "1158",
            ["INV-3200"] = "1161",
        };

    /// <summary>
    /// BudgetItemAllocation seed data - allocations for leaf budget items only.
    /// Returns (ItemCode, ProposedAmount, ApprovedAmount, Remarks).
    /// </summary>
    public static List<(string ItemCode, decimal ProposedAmount, decimal? ApprovedAmount, string? Remarks)> GetLeafAllocations() =>
    [
        // Budget 1 leaf items - المرتبات والأجور
        ("1200", 2_500_000m, 2_500_000m, "مرتبات الموظفين المؤقتين للسنة المالية"),
        ("2100", 800_000m, 750_000m, "بدل سكن للموظفين"),
        ("2200", 600_000m, 600_000m, "بدل نقل للموظفين"),
        ("2300", 1_200_000m, 1_100_000m, "مكافآت نهاية الخدمة المتوقعة"),
        ("3200", 350_000m, 350_000m, "الكتب والمطبوعات والمراجع"),
        ("3300", 480_000m, 450_000m, "إيجارات المكاتب والمعدات"),
        ("1110", 4_800_000m, 4_800_000m, "رواتب الإدارة العليا"),
        ("1120", 3_600_000m, 3_600_000m, "رواتب الكوادر الفنية"),
        ("3110", 240_000m, 240_000m, "وقود المركبات والنقل"),
        ("3120", 300_000m, 300_000m, "صيانة المباني والمرافق"),

        // Budget 2 leaf items - الاستثمارات
        ("INV-1100", 8_500_000m, 8_000_000m, "مشروع تجديد وتحسين المبنى الإداري"),
        ("INV-1200", 5_200_000m, 5_000_000m, "إنشاء قاعة مؤتمرات مجهزة"),
        ("INV-2100", 1_800_000m, 1_800_000m, "شراء أثاث مكتبي وتجهيزات"),
        ("INV-3100", 3_200_000m, 3_000_000m, "شراء حواسيب وأجهزة إلكترونية"),
        ("INV-3200", 950_000m, 950_000m, "شبكة الإنترنت والاتصالات والمودم"),
    ];
}
