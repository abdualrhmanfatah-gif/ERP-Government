using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.FinancialSettings.Common.Services;
using ERP_Government.Application.Revenue.Common.Services;
using ERP_Government.Domain.Accounting.Entities;
using ERP_Government.Domain.FinancialSettings.Entities;
using ERP_Government.Domain.FinancialSettings.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;
using Moq;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Accounting.Revenue;

public class RevenueJournalEntryServiceTests
{
    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.Today);

    private static FiscalPeriod OpenPeriodContainingToday() => new()
    {
        Id = 7,
        FiscalYearId = 2,
        Name = "الفترة الحالية",
        StartDate = new DateOnly(Today.Year, Today.Month, 1),
        EndDate = new DateOnly(Today.Year, Today.Month, DateTime.DaysInMonth(Today.Year, Today.Month)),
        IsLockedForPosting = false,
        IsActive = true
    };

    private static FiscalYear OpenFiscalYear(int id) => new()
    {
        Id = id,
        YearNumber = Today.Year,
        Name = $"{Today.Year}",
        StartDate = new DateOnly(Today.Year, 1, 1),
        EndDate = new DateOnly(Today.Year, 12, 31),
        Status = FiscalYearStatus.Open
    };

    private static Mock<DbSet<T>> MockSet<T>(IQueryable<T> data) where T : class
        => data.BuildMockForAsync();

    private static (RevenueJournalEntryService Service, Mock<IApplicationDbContext> Context, Mock<IDocumentSequenceService> Sequence) BuildService(
        FiscalPeriod period,
        FiscalYear fiscalYear,
        List<JournalEntry>? journalEntries = null)
    {
        var contextMock = new Mock<IApplicationDbContext>();
        var seqMock = new Mock<IDocumentSequenceService>();
        seqMock
            .Setup(s => s.GenerateNextNumberAsync("JournalEntry", It.IsAny<CancellationToken>()))
            .ReturnsAsync("JRN-000100");

        contextMock.Setup(x => x.FiscalPeriods).Returns(MockSet<FiscalPeriod>(new[] { period }.AsQueryable()).Object);

        var fiscalYearsMock = MockSet<FiscalYear>(new[] { fiscalYear }.AsQueryable());
        fiscalYearsMock
            .Setup(x => x.FindAsync(It.IsAny<object[]>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(fiscalYear);
        contextMock.Setup(x => x.FiscalYears).Returns(fiscalYearsMock.Object);

        var journalEntriesMock = MockSet<JournalEntry>((journalEntries ?? new List<JournalEntry>()).AsQueryable());
        contextMock.Setup(x => x.JournalEntries).Returns(journalEntriesMock.Object);
        contextMock.Setup(x => x.JournalEntryLines).Returns(new Mock<DbSet<JournalEntryLine>>().Object);
        contextMock.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        return (new RevenueJournalEntryService(contextMock.Object, seqMock.Object), contextMock, seqMock);
    }

    private static List<(int AccountId, decimal Debit, decimal Credit, string? Description)> BalancedLines() =>
        [(1, 100m, 0m, null), (2, 0m, 100m, null)];

    [Test]
    public async Task LockedPeriod_ShouldThrow()
    {
        var period = OpenPeriodContainingToday();
        period.IsLockedForPosting = true;
        var (service, _, _) = BuildService(period, OpenFiscalYear(period.FiscalYearId));

        var ex = await Should.ThrowAsync<InvalidOperationException>(
            () => service.CreateSystemJournalEntryAsync("اختبار", BalancedLines(), CancellationToken.None));

        ex.Message.ShouldBe("Fiscal period is locked for posting.");
    }

    [Test]
    public async Task FiscalYearNotOpen_ShouldThrow()
    {
        var period = OpenPeriodContainingToday();
        var year = OpenFiscalYear(period.FiscalYearId);
        year.Status = FiscalYearStatus.SoftClosed;
        var (service, _, _) = BuildService(period, year);

        var ex = await Should.ThrowAsync<InvalidOperationException>(
            () => service.CreateSystemJournalEntryAsync("اختبار", BalancedLines(), CancellationToken.None));

        ex.Message.ShouldBe("Fiscal year is not Open.");
    }

    [Test]
    public async Task FallbackPeriodOutsideToday_ShouldThrow()
    {
        var period = new FiscalPeriod
        {
            Id = 9,
            FiscalYearId = 2,
            Name = "فترة قديمة",
            StartDate = new DateOnly(2025, 1, 1),
            EndDate = new DateOnly(2025, 1, 31),
            IsActive = true
        };
        var year = OpenFiscalYear(period.FiscalYearId);
        var (service, _, _) = BuildService(period, year);

        var ex = await Should.ThrowAsync<InvalidOperationException>(
            () => service.CreateSystemJournalEntryAsync("اختبار", BalancedLines(), CancellationToken.None));

        ex.Message.ShouldBe("Document date must be within the fiscal period range.");
    }

    [Test]
    public async Task ImbalancedLines_ShouldThrow()
    {
        var period = OpenPeriodContainingToday();
        var (service, context, sequence) = BuildService(period, OpenFiscalYear(period.FiscalYearId));

        var lines = new List<(int AccountId, decimal Debit, decimal Credit, string? Description)>
        {
            (1, 100m, 0m, null),
            (2, 0m, 90m, null),
        };

        var ex = await Should.ThrowAsync<InvalidOperationException>(
            () => service.CreateSystemJournalEntryAsync("اختبار", lines, CancellationToken.None));

        ex.Message.ShouldStartWith("Imbalanced system entry:");
        sequence.Verify(s => s.GenerateNextNumberAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task ExistingSourceTuple_ShouldReturnExistingEntryWithoutCreating()
    {
        var period = OpenPeriodContainingToday();
        var existingEntry = new JournalEntry
        {
            Id = 42,
            EntryNumber = "JRN-000001",
            DocumentDate = Today,
            EntryStatus = Domain.Accounting.Enums.EntryStatus.Posted,
            PeriodId = period.Id,
            FiscalYearId = period.FiscalYearId,
            IsSystemGenerated = true,
            SourceType = "ReceiptVoucher",
            SourceId = 11,
            SourceAttempt = 1,
            SourceOperation = "Create"
        };
        var (service, _, sequence) = BuildService(period, OpenFiscalYear(period.FiscalYearId), [existingEntry]);

        var result = await service.CreateSystemJournalEntryAsync(
            "اختبار",
            BalancedLines(),
            CancellationToken.None,
            sourceType: "ReceiptVoucher",
            sourceId: 11,
            sourceOperation: "Create");

        result.Id.ShouldBe(42);
        sequence.Verify(s => s.GenerateNextNumberAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task NewSourceTuple_ShouldCreateEntryWithSourceIdentity()
    {
        var period = OpenPeriodContainingToday();
        var (service, context, _) = BuildService(period, OpenFiscalYear(period.FiscalYearId));

        JournalEntry? added = null;
        var entriesMock = Mock.Get(context.Object.JournalEntries);
        entriesMock.Setup(m => m.Add(It.IsAny<JournalEntry>()))
            .Callback<JournalEntry>(e => added = e);

        var result = await service.CreateSystemJournalEntryAsync(
            "اختبار",
            BalancedLines(),
            CancellationToken.None,
            sourceType: "DepositSlip47",
            sourceId: 3,
            sourceOperation: "Create");

        result.ShouldNotBeNull();
        result.SourceType.ShouldBe("DepositSlip47");
        result.SourceId.ShouldBe(3);
        result.SourceAttempt.ShouldBe(1);
        result.SourceOperation.ShouldBe("Create");
        result.EntryStatus.ShouldBe(Domain.Accounting.Enums.EntryStatus.Posted);
        added!.SourceType.ShouldBe("DepositSlip47");
    }
}
