using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.FinancialSettings.Common.Services;
using ERP_Government.Application.FinancialSettings.Commands.OpeningEntries;
using ERP_Government.Application.UnitTests.Accounting;
using ERP_Government.Domain.Accounting.Entities;
using ERP_Government.Domain.Accounting.Enums;
using ERP_Government.Domain.FinancialSettings.Entities;
using ERP_Government.Domain.FinancialSettings.Enums;
using Microsoft.EntityFrameworkCore;
using Moq;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.FinancialSettings.OpeningEntries;

/// <summary>
/// قيد الافتتاح للسنة التالية (M13): ترحيل الأرصدة الدائمة (الأقسام 1 و2 —
/// ويشمل 1743 كما هي) بقيدي Opening متوازن، تفرد لكل سنة، ورفض السنة غير المقفولة.
/// </summary>
[TestFixture]
public class CreateNextYearOpeningCommandTests
{
    private const int CashAccountId = 11;        // 18211
    private const int ForeignBankAccountId = 12; // 18212
    private const int CarriedSurplusAccountId = 222; // 2222
    private const int CurrentSurplusResultAccountId = 221; // 2221
    private const int OperationsAccountId = 814;  // 2814
    private const int SurplusAccountId = 822;    // 2822
    private const int LossAccountId = 743;       // 1743
    private const int RevenueAccountId = 401;    // 414221 — يُستبعد (قسم 4)

    private Mock<IApplicationDbContext> _contextMock = null!;
    private Mock<IDocumentSequenceService> _sequenceMock = null!;
    private CreateNextYearOpeningCommandHandler _handler = null!;
    private JournalEntry? _addedJournal;
    private List<JournalEntryLine> _addedLines = null!;

    [SetUp]
    public void Setup()
    {
        _contextMock = new Mock<IApplicationDbContext>();
        _sequenceMock = new Mock<IDocumentSequenceService>();
        _sequenceMock
            .Setup(s => s.GenerateNextNumberAsync("JournalEntry", It.IsAny<CancellationToken>()))
            .ReturnsAsync("JRN-000700");
        _handler = new CreateNextYearOpeningCommandHandler(_contextMock.Object, _sequenceMock.Object);
    }

    private static FiscalYear SourceYear(bool closed = true) => new()
    {
        Id = 2,
        YearNumber = 2026,
        Name = "2026",
        StartDate = new DateOnly(2026, 1, 1),
        EndDate = new DateOnly(2026, 12, 31),
        Status = closed ? FiscalYearStatus.SoftClosed : FiscalYearStatus.Open,
        IsClosed = closed
    };

    private static FiscalYear NextYear() => new()
    {
        Id = 3,
        YearNumber = 2027,
        Name = "2027",
        StartDate = new DateOnly(2027, 1, 1),
        EndDate = new DateOnly(2027, 12, 31),
        Status = FiscalYearStatus.Draft
    };

    private static FiscalYear PreviousYear() => new()
    {
        Id = 1,
        YearNumber = 2025,
        Name = "2025",
        StartDate = new DateOnly(2025, 1, 1),
        EndDate = new DateOnly(2025, 12, 31),
        Status = FiscalYearStatus.HardClosed,
        IsClosed = true
    };

    private static JournalEntryLine LedgerLine(
        int entryId,
        int fiscalYearId,
        int accountId,
        decimal debit,
        decimal credit,
        string code,
        string? sourceType = null,
        int? sourceId = null) => new()
    {
        JournalEntryId = entryId,
        AccountId = accountId,
        Debit = debit,
        Credit = credit,
        CurrencyId = 1,
        Account = new Account { Id = accountId, Code = code, Name = code },
        JournalEntry = new JournalEntry
        {
            Id = entryId,
            FiscalYearId = fiscalYearId,
            EntryStatus = EntryStatus.Posted,
            EntryType = sourceType == "YearOpening" ? MoveEntryType.Opening : MoveEntryType.Standard,
            SourceType = sourceType,
            SourceId = sourceId,
            SourceOperation = sourceType == "YearOpening" ? "Create" : null
        }
    };

    private void SetupContext(
        FiscalYear sourceYear,
        FiscalYear nextYear,
        List<JournalEntryLine> ledger,
        IReadOnlyCollection<FiscalYear>? additionalYears = null,
        IReadOnlyCollection<JournalEntry>? journalEntries = null)
    {
        var yearsMock = (additionalYears ?? []).Append(sourceYear).Append(nextYear)
            .AsQueryable().BuildMockForAsync<FiscalYear>();
        yearsMock
            .Setup(x => x.FindAsync(It.IsAny<object[]>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(sourceYear);
        yearsMock
            .Setup(x => x.FindAsync(It.IsAny<object[]>()))
            .ReturnsAsync(sourceYear);
        _contextMock.Setup(x => x.FiscalYears).Returns(yearsMock.Object);

        _addedJournal = null;
        _addedLines = [];
        var journalMock = (journalEntries ?? []).AsQueryable().BuildMockForAsync<JournalEntry>();
        journalMock.Setup(x => x.Add(It.IsAny<JournalEntry>()))
            .Callback<JournalEntry>(e => _addedJournal = e);
        _contextMock.Setup(x => x.JournalEntries).Returns(journalMock.Object);

        _contextMock.Setup(x => x.JournalEntryLines)
            .Returns(ledger.AsQueryable().BuildMockForAsync<JournalEntryLine>().Object);
        _contextMock.Setup(x => x.Accounts)
            .Returns(ledger.Select(line => line.Account).DistinctBy(account => account.Id)
                .AsQueryable().BuildMockForAsync<Account>().Object);

        _contextMock.Setup(x => x.FiscalPeriods)
            .Returns(new[]
            {
                new FiscalPeriod { Id = 21, FiscalYearId = 3, StartDate = new DateOnly(2027, 1, 1), EndDate = new DateOnly(2027, 1, 31), IsActive = true },
                new FiscalPeriod { Id = 22, FiscalYearId = 3, StartDate = new DateOnly(2027, 2, 1), EndDate = new DateOnly(2027, 2, 28), IsActive = true }
            }.AsQueryable().BuildMockForAsync<FiscalPeriod>().Object);

        var linesMock = ledger.AsQueryable().BuildMockForAsync<JournalEntryLine>();
        linesMock.Setup(x => x.Add(It.IsAny<JournalEntryLine>()))
            .Callback<JournalEntryLine>(l => _addedLines.Add(l));
        _contextMock.Setup(x => x.JournalEntryLines).Returns(linesMock.Object);

        _contextMock.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1)
            .Callback(() =>
            {
                if (_addedJournal is not null && _addedJournal.Id == 0)
                {
                    _addedJournal.Id = 55;
                }
            });
    }

    [Test]
    public async Task Handle_UsesSourceYearOpeningOnceAndAddsSourceYearMovements()
    {
        var ledger = new List<JournalEntryLine>
        {
            // افتتاحية 2025، والتي يجب ألا تضاف فوق افتتاحية 2026.
            LedgerLine(1, 1, CashAccountId, 100_000_000m, 0m, "18211", "YearOpening", 1),
            LedgerLine(1, 1, ForeignBankAccountId, 40_000_000m, 0m, "18212", "YearOpening", 1),
            LedgerLine(1, 1, CarriedSurplusAccountId, 0m, 140_000_000m, "2222", "YearOpening", 1),
            // افتتاحية 2026 = 100 مليون، وحركات 2026 = 20 مليون.
            LedgerLine(2, 2, CashAccountId, 100_000_000m, 0m, "18211", "YearOpening", 2),
            LedgerLine(2, 2, ForeignBankAccountId, 40_000_000m, 0m, "18212", "YearOpening", 2),
            LedgerLine(2, 2, CarriedSurplusAccountId, 0m, 140_000_000m, "2222", "YearOpening", 2),
            LedgerLine(3, 2, CashAccountId, 20_000_000m, 0m, "18211"),
            LedgerLine(3, 2, CurrentSurplusResultAccountId, 0m, 20_000_000m, "2221")
        };
        SetupContext(SourceYear(), NextYear(), ledger, [PreviousYear()]);

        var result = await _handler.Handle(
            new CreateNextYearOpeningCommand { SourceFiscalYearId = 2 },
            CancellationToken.None);

        result.Succeeded.ShouldBeTrue();
        _addedLines.Sum(l => l.Debit).ShouldBe(_addedLines.Sum(l => l.Credit));
        _addedLines.ShouldContain(l => l.AccountId == CashAccountId && l.Debit == 120_000_000m);
        _addedLines.ShouldContain(l => l.AccountId == ForeignBankAccountId && l.Debit == 40_000_000m);
        _addedLines.ShouldContain(l => l.AccountId == CarriedSurplusAccountId && l.Credit == 140_000_000m);
        _addedLines.ShouldContain(l => l.AccountId == CurrentSurplusResultAccountId && l.Credit == 20_000_000m);
    }

    [Test]
    public async Task Handle_WithoutSourceYearOpening_CarriesPriorOpeningAndSourceYearMovements()
    {
        var ledger = new List<JournalEntryLine>
        {
            // تأسيس سابق: افتتاحية 2025 = 100 مليون، ثم حركة 2026 = 20 مليون.
            LedgerLine(1, 1, CashAccountId, 100_000_000m, 0m, "18211", "YearOpening", 1),
            LedgerLine(1, 1, ForeignBankAccountId, 40_000_000m, 0m, "18212", "YearOpening", 1),
            LedgerLine(1, 1, CarriedSurplusAccountId, 0m, 140_000_000m, "2222", "YearOpening", 1),
            LedgerLine(2, 2, CashAccountId, 20_000_000m, 0m, "18211"),
            LedgerLine(2, 2, CurrentSurplusResultAccountId, 0m, 20_000_000m, "2221")
        };
        SetupContext(SourceYear(), NextYear(), ledger, [PreviousYear()]);

        var result = await _handler.Handle(
            new CreateNextYearOpeningCommand { SourceFiscalYearId = 2 },
            CancellationToken.None);

        result.Succeeded.ShouldBeTrue();
        _addedLines.Sum(l => l.Debit).ShouldBe(_addedLines.Sum(l => l.Credit));
        _addedLines.ShouldContain(l => l.AccountId == CashAccountId && l.Debit == 120_000_000m);
        _addedLines.ShouldContain(l => l.AccountId == ForeignBankAccountId && l.Debit == 40_000_000m);
        _addedLines.ShouldContain(l => l.AccountId == CarriedSurplusAccountId && l.Credit == 140_000_000m);
        _addedLines.ShouldContain(l => l.AccountId == CurrentSurplusResultAccountId && l.Credit == 20_000_000m);
    }

    private List<JournalEntryLine> BalancedLedger() =>
    [
        // افتتاحية 2026: نقدية مدين 1000 / 2222 دائن 1000
        LedgerLine(1, 2, CashAccountId, 1000m, 0m, "18211"),
        LedgerLine(1, 2, CarriedSurplusAccountId, 0m, 1000m, "2222"),
        // نشاط إيرادي 2026 (نقدية/إيراد) + إقفاله وفق DEP-044 (النسخة 2):
        // إيراد مدين / 2814 دائن — ثم فائض: مدين 2814 / دائن 2822 ثم مدين 2822 / دائن 2221
        LedgerLine(2, 2, CashAccountId, 300m, 0m, "18211"),
        LedgerLine(2, 2, RevenueAccountId, 0m, 300m, "414221"),
        LedgerLine(3, 2, RevenueAccountId, 300m, 0m, "414221"),
        LedgerLine(3, 2, OperationsAccountId, 0m, 300m, "2814"),
        LedgerLine(4, 2, OperationsAccountId, 300m, 0m, "2814"),
        LedgerLine(4, 2, SurplusAccountId, 0m, 300m, "2822"),
        LedgerLine(5, 2, SurplusAccountId, 300m, 0m, "2822"),
        LedgerLine(5, 2, CurrentSurplusResultAccountId, 0m, 300m, "2221")
    ];

    [Test]
    public async Task Handle_ClosedYear_CreatesBalancedOpeningEntryForNextYear()
    {
        SetupContext(SourceYear(), NextYear(), BalancedLedger());

        var result = await _handler.Handle(
            new CreateNextYearOpeningCommand { SourceFiscalYearId = 2 },
            CancellationToken.None);

        result.Succeeded.ShouldBeTrue();
        result.Value.ShouldBe(55);

        _addedJournal.ShouldNotBeNull();
        _addedJournal!.EntryType.ShouldBe(MoveEntryType.Opening);
        _addedJournal.EntryStatus.ShouldBe(EntryStatus.Posted);
        _addedJournal.FiscalYearId.ShouldBe(3);
        _addedJournal.PeriodId.ShouldBe(21);
        _addedJournal.DocumentDate.ShouldBe(new DateOnly(2027, 1, 1));
        _addedJournal.SourceType.ShouldBe("YearOpening");
        _addedJournal.SourceId.ShouldBe(3);
        _addedJournal.SourceOperation.ShouldBe("Create");

        // الأرصدة الدائمة فقط: نقدية 1300 مدين / 2222 دائن 1000 / 2221 دائن 300 — متوازنة
        _addedLines.Sum(l => l.Debit).ShouldBe(_addedLines.Sum(l => l.Credit));
        _addedLines.ShouldContain(l => l.AccountId == CashAccountId && l.Debit == 1300m);
        _addedLines.ShouldContain(l => l.AccountId == CarriedSurplusAccountId && l.Credit == 1000m);
        _addedLines.ShouldContain(l => l.AccountId == CurrentSurplusResultAccountId && l.Credit == 300m);
        // حسابات المجموعة 28 مُصفَّرة في الإقفال — لا تُرحَّل (DEP-044 §3)، وقسم الإيرادات مستبعد
        _addedLines.ShouldNotContain(l => l.AccountId == OperationsAccountId);
        _addedLines.ShouldNotContain(l => l.AccountId == SurplusAccountId);
        _addedLines.ShouldNotContain(l => l.AccountId == RevenueAccountId);
    }

    [Test]
    public async Task Handle_CarriesLossAccount1743_AsIs()
    {
        // 1743 يُرحَّل كما هو (حساب دائم) — مدين 200 مع توازن على 2222.
        var ledger = new List<JournalEntryLine>
        {
            LedgerLine(1, 2, CashAccountId, 1000m, 0m, "18211"),
            LedgerLine(1, 2, CarriedSurplusAccountId, 0m, 1200m, "2222"),
            LedgerLine(2, 2, LossAccountId, 200m, 0m, "1743")
        };
        SetupContext(SourceYear(), NextYear(), ledger);

        var result = await _handler.Handle(
            new CreateNextYearOpeningCommand { SourceFiscalYearId = 2 },
            CancellationToken.None);

        result.Succeeded.ShouldBeTrue();
        _addedLines.ShouldContain(l => l.AccountId == LossAccountId && l.Debit == 200m);
        _addedLines.ShouldNotContain(l => l.AccountId == OperationsAccountId);
        _addedLines.ShouldNotContain(l => l.AccountId == SurplusAccountId);
    }

    [Test]
    public async Task Handle_UnsettledGroup28Balance_Rejected()
    {
        // رصيد غير معالج على 2814 — يُمنع إنشاء الافتتاحية (DEP-044 §3).
        var ledger = new List<JournalEntryLine>
        {
            LedgerLine(1, 2, CashAccountId, 1000m, 0m, "18211"),
            LedgerLine(1, 2, CarriedSurplusAccountId, 0m, 1000m, "2222"),
            LedgerLine(2, 2, OperationsAccountId, 500m, 0m, "2814")
        };
        SetupContext(SourceYear(), NextYear(), ledger);

        var result = await _handler.Handle(
            new CreateNextYearOpeningCommand { SourceFiscalYearId = 2 },
            CancellationToken.None);

        result.Succeeded.ShouldBeFalse();
        result.Errors.ShouldContain(e => e.Contains("Group-28 accounts must be settled"));
        _contextMock.Verify(x => x.JournalEntries.Add(It.IsAny<JournalEntry>()), Times.Never);
    }

    [Test]
    public async Task Handle_OpenSourceYear_Rejected()
    {
        SetupContext(SourceYear(closed: false), NextYear(), BalancedLedger());

        var result = await _handler.Handle(
            new CreateNextYearOpeningCommand { SourceFiscalYearId = 2 },
            CancellationToken.None);

        result.Succeeded.ShouldBeFalse();
        result.Errors.ShouldContain(e => e.Contains("must be closed"));
    }

    [Test]
    public async Task Handle_MissingNextYear_Rejected()
    {
        var sourceYear = SourceYear();
        // السنة التالية غير موجودة — القائمة تحوي المصدر فقط
        var yearsMock = new[] { sourceYear }.AsQueryable().BuildMockForAsync<FiscalYear>();
        yearsMock
            .Setup(x => x.FindAsync(It.IsAny<object[]>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(sourceYear);
        yearsMock
            .Setup(x => x.FindAsync(It.IsAny<object[]>()))
            .ReturnsAsync(sourceYear);
        _contextMock.Setup(x => x.FiscalYears).Returns(yearsMock.Object);

        _contextMock.Setup(x => x.JournalEntries)
            .Returns(new List<JournalEntry>().AsQueryable().BuildMockForAsync<JournalEntry>().Object);

        var result = await _handler.Handle(
            new CreateNextYearOpeningCommand { SourceFiscalYearId = 2 },
            CancellationToken.None);

        result.Succeeded.ShouldBeFalse();
        result.Errors.ShouldContain(e => e.Contains("Next fiscal year not found"));
    }

    [Test]
    public async Task Handle_ExistingOpeningEntry_Rejected()
    {
        var nextYear = NextYear();
        SetupContext(SourceYear(), nextYear, BalancedLedger());
        _contextMock.Setup(x => x.JournalEntries)
            .Returns(new List<JournalEntry>
            {
                new() { Id = 90, SourceType = "YearOpening", SourceId = 3, SourceOperation = "Create" }
            }.AsQueryable().BuildMockForAsync<JournalEntry>().Object);

        var result = await _handler.Handle(
            new CreateNextYearOpeningCommand { SourceFiscalYearId = 2 },
            CancellationToken.None);

        result.Succeeded.ShouldBeFalse();
        result.Errors.ShouldContain(e => e.Contains("already exists"));
    }

    [Test]
    public async Task Handle_ReversedOpening_AllowsNewAttemptWithoutChangingPriorEntry()
    {
        var originalOpening = new JournalEntry
        {
            Id = 90,
            EntryType = MoveEntryType.Opening,
            EntryStatus = EntryStatus.Posted,
            SourceType = "YearOpening",
            SourceId = 3,
            SourceAttempt = 1,
            SourceOperation = "Create"
        };
        var reversal = new JournalEntry
        {
            Id = 91,
            EntryType = MoveEntryType.Opening,
            EntryStatus = EntryStatus.Posted,
            SourceType = "YearOpening",
            SourceId = 3,
            SourceAttempt = 1,
            SourceOperation = "Reverse",
            ReversalOfId = 90
        };
        SetupContext(SourceYear(), NextYear(), BalancedLedger(), journalEntries: [originalOpening, reversal]);

        var result = await _handler.Handle(
            new CreateNextYearOpeningCommand { SourceFiscalYearId = 2 },
            CancellationToken.None);

        result.Succeeded.ShouldBeTrue();
        _addedJournal!.SourceAttempt.ShouldBe(2);
        originalOpening.EntryStatus.ShouldBe(EntryStatus.Posted);
        reversal.EntryStatus.ShouldBe(EntryStatus.Posted);
    }
}
