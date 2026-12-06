using ERP_Government.Domain.Accounting.Entities;
using ERP_Government.Domain.Accounting.Enums;

namespace ERP_Government.Infrastructure.Data.Seeds;

/// <summary>
/// Opening-balance journal entry blueprint — structure only.
/// All Debit/Credit amounts are zeroed: the seed carries no financial figures.
/// Note: with zeroed lines this blueprint cannot be posted as-is — the
/// CK_JournalEntryLines_DebitCreditXOR check constraint requires exactly one
/// side &gt; 0 per line — and its seeding is disabled by default
/// (Seed:OpeningBalances = false, see SeedOptions).
/// </summary>
public static class JournalEntrySeedData
{
    /// <summary>
    /// Blueprint for a single opening-balance entry.
    /// </summary>
    public record OpeningBalanceBlueprint(
        int FiscalYearNumber,
        DateOnly DocumentDate,
        string Narration,
        IReadOnlyList<OpeningBalanceLine> Lines);

    /// <summary>
    /// One line of an opening-balance entry.
    /// </summary>
    public record OpeningBalanceLine(
        string AccountCode,
        decimal Debit,
        decimal Credit,
        string? Description = null);

    /// <summary>
    /// Opening-balance blueprint for fiscal year 2026 — account structure
    /// (codes + descriptions) with all amounts zeroed.
    /// </summary>
    public static OpeningBalanceBlueprint OpeningBalance2026 => new(
        FiscalYearNumber: 2026,
        DocumentDate: new DateOnly(2026, 1, 1),
        Narration: "الأرصدة الافتتاحية — السنة المالية 2026",
        Lines:
        [
            // ═══════════════════════════════════════════════════════
            // أصول ثابتة
            // ═══════════════════════════════════════════════════════
            new("1121", Debit: 0m, Credit: 0m, "مباني الإدارة — صنعاء"),
            new("1122", Debit: 0m, Credit: 0m, "مبانٍ استثمارية — عدن"),
            new("1141", Debit: 0m, Credit: 0m, "سيارات ووسائل نقل"),
            new("1151", Debit: 0m, Credit: 0m, "الأثاث والمفروشات"),
            new("1158", Debit: 0m, Credit: 0m, "أجهزة الكمبيوتر وملحقاتها"),
            new("1159", Debit: 0m, Credit: 0m, "معدات مكاتب أخرى"),
            new("1161", Debit: 0m, Credit: 0m, "البرمجيات"),
            new("1162", Debit: 0m, Credit: 0m, "التراخيص الرقمية"),

            // ═══════════════════════════════════════════════════════
            // أموال جاهزة
            // ═══════════════════════════════════════════════════════
            new("1811", Debit: 0m, Credit: 0m, "الصندوق المركزي الرئيسي"),

            // ═══════════════════════════════════════════════════════
            // حسابات بنكية
            // ═══════════════════════════════════════════════════════
            new("18211", Debit: 0m, Credit: 0m, "حساب صندوق التقاعد — البنك المركزي"),
            new("18212", Debit: 0m, Credit: 0m, "حساب صندوق الاستثمار — اليمن والكويت"),

            // ═══════════════════════════════════════════════════════
            // مخصصات الاهتلاك
            // ═══════════════════════════════════════════════════════
            new("2311", Debit: 0m, Credit: 0m, "مخصص اهتلاك المباني والإنشاءات"),
            new("2312", Debit: 0m, Credit: 0m, "مخصص اهتلاك الآلات والتجهيزات والمعدات"),
            new("2313", Debit: 0m, Credit: 0m, "مخصص اهتلاك السيارات ووسائل النقل"),
            new("2314", Debit: 0m, Credit: 0m, "مخصص اهتلاك الأثاث والمفروشات"),
            new("2318", Debit: 0m, Credit: 0m, "مخصص اهتلاك الموجودات الثابتة المعنوية"),

            // ═══════════════════════════════════════════════════════
            // التزامات جارية
            // ═══════════════════════════════════════════════════════
            new("2511", Debit: 0m, Credit: 0m, "موردون محليون - قطاع عام"),
            new("2545", Debit: 0m, Credit: 0m, "صندوق الضمان الاجتماعي"),
            new("2721", Debit: 0m, Credit: 0m, "رواتب وأجور محلية مستحقة"),

            // ═══════════════════════════════════════════════════════
            // فائض مرحل — حقوق ملكية
            // ═══════════════════════════════════════════════════════
            new("2822", Debit: 0m, Credit: 0m, "فائض النشاط الجاري (مرحّل)"),
        ]);

    /// <summary>
    /// All opening balance blueprints.
    /// </summary>
    public static IReadOnlyList<OpeningBalanceBlueprint> All =>
        [OpeningBalance2026];
}
