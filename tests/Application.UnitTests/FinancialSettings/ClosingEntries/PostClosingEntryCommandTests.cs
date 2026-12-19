using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.FinancialSettings.Commands.ClosingEntries;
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
/// ترحيل الإقفال (M9/M10/M12): قيد Posted متوازن، ربط القيد بالسجل والسنة،
/// رفض الترحيل على غير معتمد/مرحّل مسبقاً، ورفض السجل بلا أرصدة.
/// </summary>
[TestFixture]
public class PostClosingEntryCommandTests
{
    private const int RevenueAccountId = 401; // 414221
    private const int ExpenseAccountId = 301; // 36211
    private const int OperationsAccountId = 814; // 2814
    private const int SurplusAccountId = 822; // 2822
    private const int SurplusResultAccountId = 221; // 2221
    private const int LossAccountId = 743; // 1743

    private static readonly FiscalYear Year = new()
    {
        Id = 2,
        YearNumber = 2026,
        Name = "2026",
        StartDate = new DateOnly(2026, 1, 1),
        EndDate = new DateOnly(2026, 12, 31),
        Status = FiscalYearStatus.Open
    };

    private static readonly FiscalPeriod DecemberPeriod = new()
    {
        Id = 12,
        FiscalYearId = 2,
        Name = "ديسمبر",
        StartDate = new DateOnly(2026, 12, 1),
        EndDate = new DateOnly(2026, 12, 31),
        IsLockedForPosting = true,
        IsActive = true
    };

    private Mock<IApplicationDbContext> _contextMock = null!;
    private Mock<IDocumentSequenceService> _sequenceMock = null!;
    private PostClosingEntryCommandHandler _handler = null!;
    private JournalEntry? _addedJournal;
    private List<JournalEntryLine> _addedLines = null!;

    [SetUp]
    public void Setup()
    {
        Year.Status = FiscalYearStatus.Open;
        Year.IsClosed = false;
        Year.ClosingJournalEntryId = null;
        _contextMock = new Mock<IApplicationDbContext>();
        _sequenceMock = new Mock<IDocumentSequenceService>();
        _sequenceMock
            .Setup(s => s.GenerateNextNumberAsync("JournalEntry", It.IsAny<CancellationToken>()))
            .ReturnsAsync("JRN-000500");
        _handler = new PostClosingEntryCommandHandler(_contextMock.Object, _sequenceMock.Object);
    }

    private static JournalEntryLine LedgerLine(int accountId, decimal debit, decimal credit, string code, string name) => new()
    {
        JournalEntryId = 1,
        AccountId = accountId,
        Debit = debit,
        Credit = credit,
        CurrencyId = 1,
        Account = new Account { Id = accountId, Code = code, Name = name },
        JournalEntry = new JournalEntry { Id = 1, FiscalYearId = 2, EntryStatus = EntryStatus.Posted }
    };

    private void SetupContext(YearEndClosingEntry closingEntry, List<JournalEntryLine> ledgerLines)
    {
        var closingMock = new Mock<DbSet<YearEndClosingEntry>>();
        closingMock
            .Setup(x => x.FindAsync(It.IsAny<object[]>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(closingEntry);
        closingMock
            .Setup(x => x.FindAsync(It.IsAny<object[]>()))
            .ReturnsAsync(closingEntry);
        _contextMock.Setup(x => x.YearEndClosingEntries).Returns(closingMock.Object);

        var yearMock = new Mock<DbSet<FiscalYear>>();
        yearMock
            .Setup(x => x.FindAsync(It.IsAny<object[]>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Year);
        yearMock
            .Setup(x => x.FindAsync(It.IsAny<object[]>()))
            .ReturnsAsync(Year);
        _contextMock.Setup(x => x.FiscalYears).Returns(yearMock.Object);

        _contextMock.Setup(x => x.FiscalPeriods)
            .Returns(new[] { DecemberPeriod }.AsQueryable().BuildMockForAsync().Object);

        var linesMock = ledgerLines.AsQueryable().BuildMockForAsync();
        linesMock.Setup(x => x.Add(It.IsAny<JournalEntryLine>()))
            .Callback<JournalEntryLine>(l => _addedLines.Add(l));
        _contextMock.Setup(x => x.JournalEntryLines).Returns(linesMock.Object);

        _contextMock.Setup(x => x.Accounts)
            .Returns(new[]
            {
                new Account { Id = OperationsAccountId, Code = "2814", Name = "العمليات الجارية لقطاع الخدمات" },
                new Account { Id = SurplusAccountId, Code = "2822", Name = "فائض النشاط الجاري" },
                new Account { Id = SurplusResultAccountId, Code = "2221", Name = "فائض الدورة الحالية" },
                new Account { Id = LossAccountId, Code = "1743", Name = "خسائر الدورة الحالية" }
            }.AsQueryable().BuildMockForAsync().Object);

        _addedJournal = null;
        _addedLines = [];
        var journalEntriesMock = new Mock<DbSet<JournalEntry>>();
        journalEntriesMock.Setup(x => x.Add(It.IsAny<JournalEntry>()))
            .Callback<JournalEntry>(e => _addedJournal = e);
        _contextMock.Setup(x => x.JournalEntries).Returns(journalEntriesMock.Object);

        _contextMock.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1)
            .Callback(() =>
            {
                if (_addedJournal is not null && _addedJournal.Id == 0)
                {
                    _addedJournal.Id = 77;
                }
            });
    }

    private static List<JournalEntryLine> SurplusLedger() =>
    [
        LedgerLine(RevenueAccountId, 0m, 1000m, "414221", "إيرادات حصة الحكومة في التقاعد"),
        LedgerLine(ExpenseAccountId, 600m, 0m, "36211", "معاشات التقاعد (أساسي + بدلات)")
    ];

    [Test]
    public async Task Handle_ApprovedSurplus_PostsBalancedJournalAndLinks()
    {
        var closingEntry = new YearEndClosingEntry
        {
            Id = 5,
            ClosingEntryNumber = "YEC-2026-0001",
            FiscalYearId = 2,
            Status = ClosingEntryStatus.Approved,
            IsActive = true
        };
        SetupContext(closingEntry, SurplusLedger());

        var result = await _handler.Handle(new PostClosingEntryCommand { Id = 5 }, CancellationToken.None);

        result.Succeeded.ShouldBeTrue();
        result.Value.ShouldBe(77);

        _addedJournal.ShouldNotBeNull();
        _addedJournal!.EntryStatus.ShouldBe(EntryStatus.Posted);
        _addedJournal.FiscalYearId.ShouldBe(2);
        _addedJournal.PeriodId.ShouldBe(12);
        _addedJournal.SourceType.ShouldBe("YearEndClosing");
        _addedJournal.SourceId.ShouldBe(5);
        _addedJournal.SourceOperation.ShouldBe("Create");

        // القيد متوازن + سطر النتيجة 2221 — وفق DEP-044 (النسخة 2): التصفير على 2814
        // (دائن 1000 مقابل الإيرادات، مدين 600 مقابل المصروفات، مدين 400 تحويل الفائض)
        _addedLines.Sum(l => l.Debit).ShouldBe(_addedLines.Sum(l => l.Credit));
        _addedLines.ShouldContain(l => l.AccountId == SurplusResultAccountId && l.Credit == 400m);
        _addedLines.Where(l => l.AccountId == OperationsAccountId)
            .Sum(l => l.Debit - l.Credit).ShouldBe(0m);
        _addedLines.Where(l => l.AccountId == SurplusAccountId)
            .Sum(l => l.Credit - l.Debit).ShouldBe(0m);
        _addedLines.ShouldNotContain(l => l.AccountId == LossAccountId);

        // ربط القيد (M10) + إغلاق السنة
        closingEntry.JournalEntryId.ShouldBe(77);
        closingEntry.Status.ShouldBe(ClosingEntryStatus.Posted);
        Year.ClosingJournalEntryId.ShouldBe(77);
        Year.Status.ShouldBe(FiscalYearStatus.HardClosed);
        Year.IsClosed.ShouldBeTrue();

        // الترحيل يُقبل على فترة مقفلة — الإقفال هو من يقفل الفترات (استثناء مقصود)
        DecemberPeriod.IsLockedForPosting.ShouldBeTrue();
    }

    [Test]
    public async Task Handle_UnapprovedStatus_Rejected()
    {
        var closingEntry = new YearEndClosingEntry { Id = 5, FiscalYearId = 2, Status = ClosingEntryStatus.Draft };
        SetupContext(closingEntry, SurplusLedger());

        var result = await _handler.Handle(new PostClosingEntryCommand { Id = 5 }, CancellationToken.None);

        result.Succeeded.ShouldBeFalse();
        result.Errors.ShouldContain(e => e.Contains("Only approved"));
        _contextMock.Verify(x => x.JournalEntries.Add(It.IsAny<JournalEntry>()), Times.Never);
    }

    [Test]
    public async Task Handle_AlreadyPosted_Rejected()
    {
        var closingEntry = new YearEndClosingEntry
        {
            Id = 5,
            FiscalYearId = 2,
            Status = ClosingEntryStatus.Approved,
            JournalEntryId = 99
        };
        SetupContext(closingEntry, SurplusLedger());

        var result = await _handler.Handle(new PostClosingEntryCommand { Id = 5 }, CancellationToken.None);

        result.Succeeded.ShouldBeFalse();
        result.Errors.ShouldContain(e => e.Contains("already been posted"));
        _contextMock.Verify(x => x.JournalEntries.Add(It.IsAny<JournalEntry>()), Times.Never);
    }

    [Test]
    public async Task Handle_NoBalances_Rejected()
    {
        var closingEntry = new YearEndClosingEntry { Id = 5, FiscalYearId = 2, Status = ClosingEntryStatus.Approved };
        SetupContext(closingEntry, []);

        var result = await _handler.Handle(new PostClosingEntryCommand { Id = 5 }, CancellationToken.None);

        result.Succeeded.ShouldBeFalse();
        result.Errors.ShouldContain(e => e.Contains("No closing balances"));
        _contextMock.Verify(x => x.JournalEntries.Add(It.IsAny<JournalEntry>()), Times.Never);
    }
}
