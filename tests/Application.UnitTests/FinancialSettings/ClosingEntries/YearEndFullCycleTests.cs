using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.FinancialSettings.Commands.ClosingEntries;
using ERP_Government.Application.FinancialSettings.Commands.OpeningEntries;
using ERP_Government.Application.FinancialSettings.Common.Services;
using ERP_Government.Application.UnitTests.Accounting;
using ERP_Government.Domain.Accounting.Entities;
using ERP_Government.Domain.Accounting.Enums;
using ERP_Government.Domain.FinancialSettings.Entities;
using ERP_Government.Domain.FinancialSettings.Enums;
using Microsoft.EntityFrameworkCore;
using Moq;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.FinancialSettings.ClosingEntries;

/// <summary>
/// الدورة الكاملة على المعالجات الحقيقية: ترحيل إقفال 2025 (المعالجة عبر 2814/2822/2221/1743)
/// ثم إنشاء افتتاحية 2026 من الأرصدة التراكمية — التحقق: التوازن، تصفير المجموعة 28،
/// ترحيل 1743 كما هي، وخلو الافتتاحية من حسابات المجموعة 28 (DEP-044 §2/§3).
/// </summary>
[TestFixture]
public class YearEndFullCycleTests
{
    private const int CashAccountId = 11;        // 18211
    private const int CapitalAccountId = 111;    // 2111
    private const int RevenueAccountId = 401;    // 41421
    private const int ExpenseAccountId = 301;    // 352211
    private const int OperationsAccountId = 814; // 2814
    private const int SurplusAccountId = 822;    // 2822
    private const int SurplusResultAccountId = 221; // 2221
    private const int LossAccountId = 743;       // 1743

    private static readonly FiscalYear Year2025 = new()
    {
        Id = 2, YearNumber = 2025, Name = "2025",
        StartDate = new DateOnly(2025, 1, 1), EndDate = new DateOnly(2025, 12, 31),
        Status = FiscalYearStatus.Open
    };

    private static readonly FiscalYear Year2026 = new()
    {
        Id = 3, YearNumber = 2026, Name = "2026",
        StartDate = new DateOnly(2026, 1, 1), EndDate = new DateOnly(2026, 12, 31),
        Status = FiscalYearStatus.Draft
    };

    private Mock<IApplicationDbContext> _contextMock = null!;
    private Mock<IDocumentSequenceService> _sequenceMock = null!;
    private List<JournalEntryLine> _ledger = null!;
    private List<JournalEntry> _journals = null!;
    private int _nextJournalId;

    [SetUp]
    public void Setup()
    {
        _contextMock = new Mock<IApplicationDbContext>();
        _sequenceMock = new Mock<IDocumentSequenceService>();
        _sequenceMock
            .Setup(s => s.GenerateNextNumberAsync("JournalEntry", It.IsAny<CancellationToken>()))
            .ReturnsAsync("JRN-000900");
        _ledger = [];
        _journals = [];
        _nextJournalId = 77;

        var journalEntriesMock = _journals.AsQueryable().BuildMockForAsync<JournalEntry>();
        journalEntriesMock.Setup(set => set.Add(It.IsAny<JournalEntry>()))
            .Callback<JournalEntry>(_journals.Add);
        _contextMock.Setup(x => x.JournalEntries).Returns(journalEntriesMock.Object);
        var journalLinesMock = _ledger.AsQueryable().BuildMockForAsync<JournalEntryLine>();
        journalLinesMock.Setup(set => set.Add(It.IsAny<JournalEntryLine>()))
            .Callback<JournalEntryLine>(line =>
            {
                line.JournalEntry = _journals.Single(journal => journal.Id == line.JournalEntryId);
                _ledger.Add(line);
            });
        _contextMock.Setup(x => x.JournalEntryLines).Returns(journalLinesMock.Object);
        var fiscalYears = new[] { Year2025, Year2026 };
        var fiscalYearsMock = fiscalYears.AsQueryable().BuildMockForAsync<FiscalYear>();
        fiscalYearsMock
            .Setup(x => x.FindAsync(It.IsAny<object[]>(), It.IsAny<CancellationToken>()))
            .Returns<object[], CancellationToken>((keys, _) => ValueTask.FromResult(fiscalYears.SingleOrDefault(year => year.Id == (int)keys[0])));
        fiscalYearsMock
            .Setup(x => x.FindAsync(It.IsAny<object[]>()))
            .Returns<object[]>(keys => ValueTask.FromResult(fiscalYears.SingleOrDefault(year => year.Id == (int)keys[0])));
        _contextMock.Setup(x => x.FiscalYears).Returns(fiscalYearsMock.Object);
        _contextMock.Setup(x => x.FiscalPeriods)
            .Returns(new[]
            {
                new FiscalPeriod { Id = 12, FiscalYearId = 2, Name = "Q4", StartDate = new DateOnly(2025, 10, 1), EndDate = new DateOnly(2025, 12, 31), IsActive = true },
                new FiscalPeriod { Id = 21, FiscalYearId = 3, Name = "يناير", StartDate = new DateOnly(2026, 1, 1), EndDate = new DateOnly(2026, 1, 31), IsActive = true }
            }.AsQueryable().BuildMockForAsync<FiscalPeriod>().Object);
        _contextMock.Setup(x => x.Accounts)
            .Returns(new[]
            {
                new Account { Id = CashAccountId, Code = "18211", Name = "البنك المركزي" },
                new Account { Id = CapitalAccountId, Code = "2111", Name = "مساهمة الحكومة" },
                new Account { Id = RevenueAccountId, Code = "41421", Name = "إيرادات حصة الحكومة" },
                new Account { Id = ExpenseAccountId, Code = "352211", Name = "معاشات التقاعد" },
                new Account { Id = OperationsAccountId, Code = "2814", Name = "العمليات الجارية لقطاع الخدمات" },
                new Account { Id = SurplusAccountId, Code = "2822", Name = "فائض النشاط الجاري" },
                new Account { Id = SurplusResultAccountId, Code = "2221", Name = "فائض الدورة الحالية" },
                new Account { Id = LossAccountId, Code = "1743", Name = "خسائر الدورة الحالية" }
            }.AsQueryable().BuildMockForAsync().Object);
        _contextMock.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1)
            .Callback(() =>
            {
                foreach (var journal in _journals.Where(j => j.Id == 0))
                {
                    journal.Id = _nextJournalId++;
                }
            });
    }

    private static JournalEntryLine LedgerLine(int entryId, int accountId, string code, decimal debit, decimal credit) => new()
    {
        JournalEntryId = entryId,
        AccountId = accountId,
        Debit = debit,
        Credit = credit,
        CurrencyId = 1,
        Account = new Account { Id = accountId, Code = code },
        JournalEntry = new JournalEntry { Id = entryId, FiscalYearId = 2, EntryStatus = EntryStatus.Posted }
    };

    [Test]
    public async Task FullCycle_Close2025_ThenOpening2026_IsBalancedWithoutGroup28()
    {
        // دفتر 2025: افتتاحية (نقدية 2M / رأس مال 2M) + نشاط (إيراد 5M، مصروف 6M)
        _ledger.AddRange(
            LedgerLine(1, CashAccountId, "18211", 2_000_000m, 0m),
            LedgerLine(1, CapitalAccountId, "2111", 0m, 2_000_000m),
            LedgerLine(2, CashAccountId, "18211", 5_000_000m, 0m),
            LedgerLine(2, RevenueAccountId, "41421", 0m, 5_000_000m),
            LedgerLine(3, ExpenseAccountId, "352211", 6_000_000m, 0m),
            LedgerLine(3, CashAccountId, "18211", 0m, 6_000_000m));

        // 1) ترحيل الإقفال
        var closingRecord = new YearEndClosingEntry
        {
            Id = 5, ClosingEntryNumber = "YEC-2025-0001", FiscalYearId = 2,
            Status = ClosingEntryStatus.Approved, IsActive = true
        };
        var closingSetMock = new Mock<DbSet<YearEndClosingEntry>>();
        closingSetMock
            .Setup(x => x.FindAsync(It.IsAny<object[]>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(closingRecord);
        closingSetMock
            .Setup(x => x.FindAsync(It.IsAny<object[]>()))
            .ReturnsAsync(closingRecord);
        _contextMock.Setup(x => x.YearEndClosingEntries).Returns(closingSetMock.Object);

        var postHandler = new PostClosingEntryCommandHandler(_contextMock.Object, _sequenceMock.Object);
        var postResult = await postHandler.Handle(new PostClosingEntryCommand { Id = 5 }, CancellationToken.None);

        postResult.Succeeded.ShouldBeTrue();

        // قيد الإقفال: متوازن، 2814 = 0 و2822 = 0 داخلياً، العجز 1M في 1743
        var closingJournal = _journals.Single(j => j.SourceType == "YearEndClosing");
        var closingLines = _ledger.Where(l => l.JournalEntryId == closingJournal.Id).ToList();
        closingLines.Sum(l => l.Debit).ShouldBe(closingLines.Sum(l => l.Credit));
        closingLines.Where(l => l.AccountId == OperationsAccountId)
            .Sum(l => l.Debit - l.Credit).ShouldBe(0m);
        closingLines.Where(l => l.AccountId == SurplusAccountId)
            .Sum(l => l.Credit - l.Debit).ShouldBe(0m);
        closingLines.ShouldContain(l => l.AccountId == LossAccountId && l.Debit == 1_000_000m);

        // 2) إنشاء افتتاحية 2026 — بعد الإقفال مباشرة
        var openingHandler = new CreateNextYearOpeningCommandHandler(_contextMock.Object, _sequenceMock.Object);
        var openingResult = await openingHandler.Handle(
            new CreateNextYearOpeningCommand { SourceFiscalYearId = 2 }, CancellationToken.None);

        openingResult.Succeeded.ShouldBeTrue();

        var openingJournal = _journals.Single(j => j.SourceType == "YearOpening");
        var openingLines = _ledger.Where(l => l.JournalEntryId == openingJournal.Id).ToList();

        // متوازنة، وخالية من حسابات المجموعة 28 وقسم الإيرادات
        openingLines.Sum(l => l.Debit).ShouldBe(openingLines.Sum(l => l.Credit));
        openingLines.ShouldNotContain(l => l.AccountId == OperationsAccountId);
        openingLines.ShouldNotContain(l => l.AccountId == SurplusAccountId);
        openingLines.ShouldNotContain(l => l.AccountId == RevenueAccountId);

        // الأرصدة الدائمة الصحيحة: نقدية 1M مدين / رأس المال 2M دائن / 1743 مدين 1M
        openingLines.ShouldContain(l => l.AccountId == CashAccountId && l.Debit == 1_000_000m);
        openingLines.ShouldContain(l => l.AccountId == CapitalAccountId && l.Credit == 2_000_000m);
        openingLines.ShouldContain(l => l.AccountId == LossAccountId && l.Debit == 1_000_000m);
    }
}
