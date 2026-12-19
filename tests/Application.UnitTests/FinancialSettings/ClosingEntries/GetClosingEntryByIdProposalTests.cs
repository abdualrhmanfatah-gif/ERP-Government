using AutoMapper;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.FinancialSettings.Common.DTOs;
using ERP_Government.Application.FinancialSettings.Queries.ClosingEntries;
using ERP_Government.Application.UnitTests.Accounting;
using ERP_Government.Domain.Accounting.Entities;
using ERP_Government.Domain.Accounting.Enums;
using ERP_Government.Domain.FinancialSettings.Entities;
using ERP_Government.Domain.FinancialSettings.Enums;
using Moq;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.FinancialSettings.ClosingEntries;

/// <summary>
/// مقترح الإقفال المحسوب عند الطلب (M8): للسجلات Draft/Approved فقط،
/// متوازن ومطابق لأرصدة قيود Posted للسنة؛ وبعد الترحيل لا يُحسب.
/// </summary>
[TestFixture]
public class GetClosingEntryByIdProposalTests
{
    private const int RevenueAccountId = 401; // 414221
    private const int ExpenseAccountId = 301; // 36211
    private const int OperationsAccountId = 814; // 2814
    private const int SurplusAccountId = 822; // 2822
    private const int SurplusResultAccountId = 221; // 2221
    private const int LossAccountId = 743; // 1743

    private Mock<IApplicationDbContext> _contextMock = null!;
    private Mock<IMapper> _mapperMock = null!;
    private GetClosingEntryByIdQueryHandler _handler = null!;
    private ClosingEntryDto _dto = null!;

    [SetUp]
    public void Setup()
    {
        _contextMock = new Mock<IApplicationDbContext>();
        _mapperMock = new Mock<IMapper>();
        _dto = new ClosingEntryDto();
        _mapperMock
            .Setup(m => m.Map<ClosingEntryDto>(It.IsAny<YearEndClosingEntry>()))
            .Returns(_dto);
        _handler = new GetClosingEntryByIdQueryHandler(_contextMock.Object, _mapperMock.Object);
    }

    private void SetupLedger()
    {
        var lines = new List<JournalEntryLine>
        {
            new()
            {
                JournalEntryId = 1, AccountId = RevenueAccountId, Debit = 0m, Credit = 1000m, CurrencyId = 1,
                Account = new Account { Id = RevenueAccountId, Code = "414221", Name = "إيرادات حصة الحكومة في التقاعد" },
                JournalEntry = new JournalEntry { Id = 1, FiscalYearId = 2, EntryStatus = EntryStatus.Posted }
            },
            new()
            {
                JournalEntryId = 1, AccountId = ExpenseAccountId, Debit = 600m, Credit = 0m, CurrencyId = 1,
                Account = new Account { Id = ExpenseAccountId, Code = "36211", Name = "معاشات التقاعد (أساسي + بدلات)" },
                JournalEntry = new JournalEntry { Id = 1, FiscalYearId = 2, EntryStatus = EntryStatus.Posted }
            },
            // رصيد افتتاحي دائن 100 على 2822 (قيود السنة نفسها)
            new()
            {
                JournalEntryId = 2, AccountId = SurplusAccountId, Debit = 0m, Credit = 100m, CurrencyId = 1,
                Account = new Account { Id = SurplusAccountId, Code = "2822", Name = "فائض النشاط الجاري" },
                JournalEntry = new JournalEntry { Id = 2, FiscalYearId = 2, EntryStatus = EntryStatus.Posted }
            }
        };

        _contextMock.Setup(x => x.JournalEntryLines)
            .Returns(lines.AsQueryable().BuildMockForAsync().Object);

        _contextMock.Setup(x => x.Accounts)
            .Returns(new[]
            {
                new Account { Id = OperationsAccountId, Code = "2814", Name = "العمليات الجارية لقطاع الخدمات" },
                new Account { Id = SurplusAccountId, Code = "2822", Name = "فائض النشاط الجاري" },
                new Account { Id = SurplusResultAccountId, Code = "2221", Name = "فائض الدورة الحالية" },
                new Account { Id = LossAccountId, Code = "1743", Name = "خسائر الدورة الحالية" }
            }.AsQueryable().BuildMockForAsync().Object);
    }

    [Test]
    public async Task Handle_DraftEntry_ComputesBalancedProposalMatchingLedger()
    {
        var entry = new YearEndClosingEntry
        {
            Id = 5,
            FiscalYearId = 2,
            FiscalYear = new FiscalYear { Id = 2, Name = "2026" },
            Status = ClosingEntryStatus.Draft
        };
        _contextMock.Setup(x => x.YearEndClosingEntries)
            .Returns(new[] { entry }.AsQueryable().BuildMockForAsync().Object);
        SetupLedger();

        var result = await _handler.Handle(new GetClosingEntryByIdQuery { Id = 5 }, CancellationToken.None);

        result.Succeeded.ShouldBeTrue();
        _dto.Proposal.ShouldNotBeNull();
        var proposal = _dto.Proposal!;

        // مطابق لأرصدة دفتر الأستاذ: إيراد 1000، مصروف 600، افتتاحي 2822 دائن 100
        // (NetResult = نتيجة النشاط للسنة: 1000 − 600)
        proposal.ResultType.ShouldBe("Surplus");
        proposal.NetResult.ShouldBe(400m);
        proposal.Lines.Sum(l => l.Debit).ShouldBe(proposal.Lines.Sum(l => l.Credit));

        // 2822 = 0 بعد التسلسل: 100 افتتاحي + سطور القيد المقترح
        var final2822 = 100m
            + proposal.Lines.Where(l => l.AccountCode == "2822").Sum(l => l.Credit - l.Debit);
        final2822.ShouldBe(0m);

        // 2814 = 0 بعد التسلسل (DEP-044 §3)
        proposal.Lines.Where(l => l.AccountCode == "2814")
            .Sum(l => l.Debit - l.Credit).ShouldBe(0m);
    }

    [Test]
    public async Task Handle_PostedEntry_DoesNotRecompute()
    {
        var entry = new YearEndClosingEntry
        {
            Id = 5,
            FiscalYearId = 2,
            FiscalYear = new FiscalYear { Id = 2, Name = "2026" },
            Status = ClosingEntryStatus.Posted,
            JournalEntryId = 77
        };
        _contextMock.Setup(x => x.YearEndClosingEntries)
            .Returns(new[] { entry }.AsQueryable().BuildMockForAsync().Object);

        var result = await _handler.Handle(new GetClosingEntryByIdQuery { Id = 5 }, CancellationToken.None);

        result.Succeeded.ShouldBeTrue();
        _dto.Proposal.ShouldBeNull();
    }
}
