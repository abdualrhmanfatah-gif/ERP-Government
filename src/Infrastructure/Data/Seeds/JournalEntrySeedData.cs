using ERP_Government.Domain.Accounting.Entities;
using ERP_Government.Domain.Accounting.Enums;

namespace ERP_Government.Infrastructure.Data.Seeds;

/// <summary>
/// Seed data for the supplied balanced 2025 journal entries.
/// </summary>
public static class JournalEntrySeedData
{
    public record JournalEntryBlueprint(
        string EntryNumber,
        int FiscalYearNumber,
        DateOnly DocumentDate,
        string JournalCode,
        MoveEntryType EntryType,
        string Narration,
        IReadOnlyList<JournalEntryLineBlueprint> Lines);

    public record JournalEntryLineBlueprint(
        string AccountCode,
        decimal Debit,
        decimal Credit,
        string? Description = null);

    public static IReadOnlyList<JournalEntryBlueprint> All =>
    [
        new(
            EntryNumber: "SEED-2025-001",
            FiscalYearNumber: 2025,
            DocumentDate: new DateOnly(2025, 1, 1),
            JournalCode: "JR-GEN",
            EntryType: MoveEntryType.Opening,
            Narration: "إثبات الرصيد الافتتاحي المقيد للنقدية بالبنوك في بداية العام المالي",
            Lines:
            [
                new("18211", 2_323_206_298.18m, 0m, "رصيد افتتاحي معتمد لحساب صندوق التقاعد بالبنك المركزي"),
                new("2111", 0m, 2_323_206_298.18m, "المخصص الافتتاحي العام لمساهمة الحكومة - رأس المال المدفوع"),
            ]),
        new(
            EntryNumber: "SEED-2025-002",
            FiscalYearNumber: 2025,
            DocumentDate: new DateOnly(2025, 6, 15),
            JournalCode: "JR-GEN",
            EntryType: MoveEntryType.Standard,
            Narration: "إثبات توريد إيرادات إيجار المباني واستلام مرتجع معاشات المتقاعدين من بنك الكريمي",
            Lines:
            [
                new("18211", 135_249_691m, 0m, "إيداع الإيجارات ومرتجع بنك الكريمي"),
                new("4521", 0m, 69_804_000m, "إيراد إيجار مباني في الداخل"),
                new("2611", 0m, 65_445_691m, "مرتجع بنك الكريمي"),
            ]),
        new(
            EntryNumber: "SEED-2025-003",
            FiscalYearNumber: 2025,
            DocumentDate: new DateOnly(2025, 8, 20),
            JournalCode: "JR-GEN",
            EntryType: MoveEntryType.Standard,
            Narration: "إثبات مبالغ الدعم الحكومي المودعة بحساب البنك لحساب إيرادات قطاع الخدمات",
            Lines:
            [
                new("18211", 5_441_500_570m, 0m, "إيداع مبالغ الدعم المعزز"),
                new("41421", 0m, 5_441_500_570m, "إيرادات حصة الحكومة في التقاعد"),
            ]),
        new(
            EntryNumber: "SEED-2025-004",
            FiscalYearNumber: 2025,
            DocumentDate: new DateOnly(2025, 12, 31),
            JournalCode: "JR-GEN",
            EntryType: MoveEntryType.Standard,
            Narration: "إثبات شراء الموجودات الثابتة وصرف نفقات النشاط التشغيلي الجاري والمرتبات بالشيك",
            Lines:
            [
                new("1134", 3_297_563m, 0m, "آلات وتجهيزات إدارية"),
                new("3111", 53_771_000m, 0m, "مرتبات الموظفين الدائمين"),
                new("32152", 173_000m, 0m, "القرطاسية ولوازم الكتابة"),
                new("3399", 15_565_437m, 0m, "مستلزمات خدمية أخرى ومختلفة"),
                new("36322", 4_293_000m, 0m, "تعويضات وغرامات للقطاع الخاص"),
                new("18211", 0m, 77_100_000m, "صرف النفقات والأصول بالشيك البنكي"),
            ]),
        new(
            EntryNumber: "SEED-2025-005",
            FiscalYearNumber: 2025,
            DocumentDate: new DateOnly(2025, 12, 31),
            JournalCode: "JR-GEN",
            EntryType: MoveEntryType.Standard,
            Narration: "إثبات صرف المعاشات التقاعدية الأساسية السنوية",
            Lines:
            [
                new("352211", 6_441_500_570m, 0m, "معاشات التقاعد الأساسية والبدلات"),
                new("18211", 0m, 6_441_500_570m, "سداد المعاشات للمستحقين"),
            ]),
        new(
            EntryNumber: "SEED-2025-006",
            FiscalYearNumber: 2025,
            DocumentDate: new DateOnly(2025, 12, 31),
            JournalCode: "JR-GEN",
            EntryType: MoveEntryType.Standard,
            Narration: "إثبات قيد إهلاك الأصول الثابتة السنوي بنسبة 20% قسط ثابت",
            Lines:
            [
                new("35112", 659_512.60m, 0m, "الإهلاك السنوي للآلات والتجهيزات والمعدات"),
                new("2312", 0m, 659_512.60m, "مجمع إهلاك الآلات والتجهيزات والمعدات"),
            ]),
        new(
            EntryNumber: "SEED-2025-008",
            FiscalYearNumber: 2025,
            DocumentDate: new DateOnly(2025, 12, 31),
            JournalCode: "JR-GEN",
            EntryType: MoveEntryType.Standard,
            Narration: "إثبات قسط الإهلاك السنوي المشترك للأثاث",
            Lines:
            [
                new("35114", 960_000m, 0m, "إهلاك الأثاث والمفروشات"),
                new("2314", 0m, 960_000m, "مجمع إهلاك الأثاث والمفروشات"),
            ]),
        new(
            EntryNumber: "SEED-2025-009",
            FiscalYearNumber: 2025,
            DocumentDate: new DateOnly(2025, 1, 1),
            JournalCode: "JR-GEN",
            EntryType: MoveEntryType.Standard,
            Narration: "إثبات تقييم أصول الأثاث لعام 2025م",
            Lines:
            [
                new("11511", 7_500_000m, 0m, "تقييم أصول الأثاث"),
                new("2111", 0m, 7_500_000m, "مساهمة الحكومة - رأس المال المدفوع"),
            ]),
        new(
            EntryNumber: "SEED-2025-010",
            FiscalYearNumber: 2025,
            DocumentDate: new DateOnly(2025, 12, 31),
            JournalCode: "JR-GEN",
            EntryType: MoveEntryType.Standard,
            Narration: "إثبات مستحق شركة ثمار اليمن ومؤسسة يوث فيشون للتنمية",
            Lines:
            [
                new("32152", 8_000_000m, 0m, "القرطاسية والمطبوعات"),
                new("3399", 52_300_000m, 0m, "الخدمات المستحقة"),
                new("36322", 12_837_500m, 0m, "تعويضات وغرامات للقطاع الخاص"),
                new("2531", 0m, 73_137_500m, "دائنون متنوعون محليون"),
            ]),
    ];
}
