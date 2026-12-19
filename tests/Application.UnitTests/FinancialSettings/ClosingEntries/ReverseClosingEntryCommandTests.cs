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
/// عكس الإقفال (M11): قيد عكسي Posted بأسطر معكوسة + القيد الأصلي Reversed + فتح السنة
/// وفكّ قفل الفترات + سجل إقفال عكسي مرتبط + إتاحة توليد إقفال جديد (IsActive=false).
/// </summary>
[TestFixture]
public class ReverseClosingEntryCommandTests
{
    private const int RevenueAccountId = 401; // 414221
    private const int SurplusAccountId = 822; // 2822

    private static FiscalYear Year() => new()
    {
        Id = 2,
        YearNumber = 2026,
        Name = "2026",
        StartDate = new DateOnly(2026, 1, 1),
        EndDate = new DateOnly(2026, 12, 31),
        Status = FiscalYearStatus.SoftClosed,
        IsClosed = true,
        ClosingJournalEntryId = 10
    };

    private Mock<IApplicationDbContext> _contextMock = null!;
    private Mock<IDocumentSequenceService> _sequenceMock = null!;
    private ReverseClosingEntryCommandHandler _handler = null!;
    private JournalEntry? _addedReversalJournal;
    private List<JournalEntryLine> _addedReversalLines = [];
    private YearEndClosingEntry? _addedReversalRecord;

    [SetUp]
    public void Setup()
    {
        _contextMock = new Mock<IApplicationDbContext>();
        _sequenceMock = new Mock<IDocumentSequenceService>();
        _sequenceMock
            .Setup(s => s.GenerateNextNumberAsync("JournalEntry", It.IsAny<CancellationToken>()))
            .ReturnsAsync("JRN-000600");
        _handler = new ReverseClosingEntryCommandHandler(_contextMock.Object, _sequenceMock.Object);
    }

    private static JournalEntryLine ClosingLine(int id, int accountId, decimal debit, decimal credit) => new()
    {
        Id = id,
        JournalEntryId = 10,
        Sequence = id,
        AccountId = accountId,
        Debit = debit,
        Credit = credit,
        CurrencyId = 1
    };

    private void SetupContext(
        YearEndClosingEntry original,
        JournalEntry postedJournal,
        FiscalYear fiscalYear,
        IReadOnlyCollection<FiscalYear>? laterYears = null,
        IReadOnlyCollection<JournalEntry>? laterEntries = null)
    {
        var closingMock = new[] { original }.AsQueryable().BuildMockForAsync<YearEndClosingEntry>();
        closingMock
            .Setup(x => x.Add(It.IsAny<YearEndClosingEntry>()))
            .Callback<YearEndClosingEntry>(e => _addedReversalRecord = e);
        _contextMock.Setup(x => x.YearEndClosingEntries).Returns(closingMock.Object);

        var yearMock = (new[] { fiscalYear }.Concat(laterYears ?? []).AsQueryable())
            .BuildMockForAsync<FiscalYear>();
        yearMock
            .Setup(x => x.FindAsync(It.IsAny<object[]>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(fiscalYear);
        _contextMock.Setup(x => x.FiscalYears).Returns(yearMock.Object);

        var journalMock = (new[] { postedJournal }.Concat(laterEntries ?? []).AsQueryable())
            .BuildMockForAsync<JournalEntry>();
        journalMock
            .Setup(x => x.FindAsync(It.IsAny<object[]>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(postedJournal);
        journalMock
            .Setup(x => x.FindAsync(It.IsAny<object[]>()))
            .ReturnsAsync(postedJournal);
        journalMock.Setup(x => x.Add(It.IsAny<JournalEntry>()))
            .Callback<JournalEntry>(e => _addedReversalJournal = e);
        _contextMock.Setup(x => x.JournalEntries).Returns(journalMock.Object);

        _addedReversalLines = [];
        var linesMock = new List<JournalEntryLine>
        {
            ClosingLine(1, RevenueAccountId, 1000m, 0m),
            ClosingLine(2, SurplusAccountId, 0m, 1000m)
        }.AsQueryable().BuildMockForAsync<JournalEntryLine>();
        linesMock.Setup(x => x.Add(It.IsAny<JournalEntryLine>()))
            .Callback<JournalEntryLine>(l => _addedReversalLines.Add(l));
        _contextMock.Setup(x => x.JournalEntryLines).Returns(linesMock.Object);

        var periodsMock = new List<FiscalPeriod>
        {
            new() { Id = 12, FiscalYearId = 2, IsLockedForPosting = true, IsActive = true }
        }.AsQueryable().BuildMockForAsync<FiscalPeriod>();
        _contextMock.Setup(x => x.FiscalPeriods).Returns(periodsMock.Object);

        _contextMock.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1)
            .Callback(() =>
            {
                if (_addedReversalJournal is not null && _addedReversalJournal.Id == 0)
                {
                    _addedReversalJournal.Id = 88;
                }
            });
    }

    [Test]
    public async Task Handle_PostedClosing_ReversesJournalReopensYearAndLinks()
    {
        var fiscalYear = Year();
        var postedJournal = new JournalEntry
        {
            Id = 10,
            EntryNumber = "JRN-000500",
            DocumentDate = new DateOnly(2026, 12, 31),
            EntryStatus = EntryStatus.Posted,
            PeriodId = 12,
            FiscalYearId = 2,
            SourceType = "YearEndClosing",
            SourceId = 5,
            SourceOperation = "Create"
        };
        var original = new YearEndClosingEntry
        {
            Id = 5,
            ClosingEntryNumber = "YEC-2026-0001",
            FiscalYearId = 2,
            FiscalYear = fiscalYear,
            Status = ClosingEntryStatus.Posted,
            JournalEntryId = 10,
            IsActive = true
        };
        SetupContext(original, postedJournal, fiscalYear);

        var result = await _handler.Handle(
            new ReverseClosingEntryCommand { Id = 5, Reason = "خطأ في الأرصدة" },
            CancellationToken.None);

        result.Succeeded.ShouldBeTrue();

        // القيد العكسي: Posted + ReversalOfId + أسطر معكوسة
        _addedReversalJournal.ShouldNotBeNull();
        _addedReversalJournal!.EntryStatus.ShouldBe(EntryStatus.Posted);
        _addedReversalJournal.ReversalOfId.ShouldBe(10);
        _addedReversalJournal.SourceOperation.ShouldBe("Reverse");
        _addedReversalJournal.SourceType.ShouldBe("YearEndClosing");
        _addedReversalJournal.PeriodId.ShouldBe(12);
        _addedReversalLines.Count.ShouldBe(2);
        _addedReversalLines.ShouldContain(l => l.AccountId == RevenueAccountId && l.Debit == 0m && l.Credit == 1000m);
        _addedReversalLines.ShouldContain(l => l.AccountId == SurplusAccountId && l.Debit == 1000m && l.Credit == 0m);
        _addedReversalLines.Sum(l => l.Debit).ShouldBe(_addedReversalLines.Sum(l => l.Credit));

        // القيد الأصلي معكوس
        postedJournal.EntryStatus.ShouldBe(EntryStatus.Posted);

        // فتح السنة وفكّ الفترات
        fiscalYear.Status.ShouldBe(FiscalYearStatus.Open);
        fiscalYear.IsClosed.ShouldBeFalse();
        fiscalYear.ClosingJournalEntryId.ShouldBeNull();

        // سجل الإقفال العكسي مرتبط بالقيد العكسي + الأصل معكوس وغير نشط
        _addedReversalRecord.ShouldNotBeNull();
        _addedReversalRecord!.IsReversal.ShouldBeTrue();
        _addedReversalRecord.ReversalOfId.ShouldBe(5);
        _addedReversalRecord.JournalEntryId.ShouldBe(88);
        _addedReversalRecord.Status.ShouldBe(ClosingEntryStatus.Posted);
        _addedReversalRecord.IsActive.ShouldBeFalse();
        original.Status.ShouldBe(ClosingEntryStatus.Reversed);
        original.IsActive.ShouldBeFalse();
    }

    [Test]
    public async Task Handle_NotPostedStatus_Rejected()
    {
        var fiscalYear = Year();
        var original = new YearEndClosingEntry
        {
            Id = 5,
            FiscalYearId = 2,
            FiscalYear = fiscalYear,
            Status = ClosingEntryStatus.Approved,
            JournalEntryId = 10
        };
        SetupContext(original, new JournalEntry { Id = 10, EntryStatus = EntryStatus.Posted }, fiscalYear);

        var result = await _handler.Handle(new ReverseClosingEntryCommand { Id = 5 }, CancellationToken.None);

        result.Succeeded.ShouldBeFalse();
        result.Errors.ShouldContain(e => e.Contains("Only posted"));
    }

    [Test]
    public async Task Handle_AlreadyReversedJournal_Rejected()
    {
        var fiscalYear = Year();
        var postedJournal = new JournalEntry { Id = 10, EntryStatus = EntryStatus.Reversed };
        var original = new YearEndClosingEntry
        {
            Id = 5,
            FiscalYearId = 2,
            FiscalYear = fiscalYear,
            Status = ClosingEntryStatus.Posted,
            JournalEntryId = 10
        };
        SetupContext(original, postedJournal, fiscalYear);

        var result = await _handler.Handle(new ReverseClosingEntryCommand { Id = 5 }, CancellationToken.None);

        result.Succeeded.ShouldBeFalse();
        result.Errors.ShouldContain(e => e.Contains("already been reversed"));
    }

    [Test]
    public async Task Handle_LaterFiscalYearHasActivePosting_ReversalRejected()
    {
        var fiscalYear = Year();
        var laterYear = new FiscalYear
        {
            Id = 3,
            YearNumber = 2027,
            StartDate = new DateOnly(2027, 1, 1),
            EndDate = new DateOnly(2027, 12, 31)
        };
        var closingJournal = new JournalEntry
        {
            Id = 10,
            EntryStatus = EntryStatus.Posted,
            FiscalYearId = 2,
            SourceType = "YearEndClosing",
            SourceId = 5,
            SourceOperation = "Create"
        };
        var original = new YearEndClosingEntry
        {
            Id = 5,
            FiscalYearId = 2,
            FiscalYear = fiscalYear,
            Status = ClosingEntryStatus.Posted,
            JournalEntryId = 10,
            IsActive = true
        };
        var laterPosting = new JournalEntry { Id = 20, FiscalYearId = 3, EntryStatus = EntryStatus.Posted };
        SetupContext(original, closingJournal, fiscalYear, [laterYear], [laterPosting]);

        var result = await _handler.Handle(new ReverseClosingEntryCommand { Id = 5 }, CancellationToken.None);

        result.Succeeded.ShouldBeFalse();
        result.Errors.ShouldContain(error => error.Contains("later fiscal years contain posted entries"));
        _addedReversalJournal.ShouldBeNull();
        fiscalYear.IsClosed.ShouldBeTrue();
    }
}
