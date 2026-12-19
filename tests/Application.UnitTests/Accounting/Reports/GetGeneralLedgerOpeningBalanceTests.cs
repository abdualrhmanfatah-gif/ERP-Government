using ERP_Government.Application.Accounting.Reports.Common;
using ERP_Government.Application.Accounting.Reports.GeneralLedger;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.UnitTests.Accounting;
using ERP_Government.Domain.Accounting.Entities;
using ERP_Government.Domain.Accounting.Enums;
using ERP_Government.Domain.Security.Entities;
using Microsoft.EntityFrameworkCore;
using Moq;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Accounting.Reports;

[TestFixture]
public class GetGeneralLedgerOpeningBalanceTests
{
    [Test]
    public async Task Handle_MidYearRange_ShowsPriorBalanceThenRangeMovements()
    {
        var context = new Mock<IApplicationDbContext>();
        var user = new Mock<IUser>();
        user.Setup(value => value.Id).Returns(7);
        var bank = Account(1, "18211", AccountGroupType.Asset);
        var capital = Account(2, "2111", AccountGroupType.Equity);
        var expense = Account(3, "3111", AccountGroupType.Expense);
        var lines = new List<JournalEntryLine>
        {
            Line(1, 1, bank, 1000m, 0m, new DateOnly(2025, 1, 1)),
            Line(1, 1, capital, 0m, 1000m, new DateOnly(2025, 1, 1)),
            Line(2, 2, bank, 1000m, 0m, new DateOnly(2026, 1, 1), "YearOpening", 2, "Create", MoveEntryType.Opening),
            Line(2, 2, capital, 0m, 1000m, new DateOnly(2026, 1, 1), "YearOpening", 2, "Create", MoveEntryType.Opening),
            Line(3, 2, bank, 25m, 0m, new DateOnly(2026, 7, 15)),
            Line(3, 2, expense, 0m, 25m, new DateOnly(2026, 7, 15)),
        };
        context.Setup(value => value.Accounts)
            .Returns(new[] { bank, capital, expense }.AsQueryable().BuildMockForAsync<Account>().Object);
        context.Setup(value => value.JournalEntryLines)
            .Returns(lines.AsQueryable().BuildMockForAsync<JournalEntryLine>().Object);
        var auditLogs = new Mock<DbSet<SecurityAuditLog>>();
        auditLogs.Setup(value => value.Add(It.IsAny<SecurityAuditLog>()));
        context.Setup(value => value.SecurityAuditLogs).Returns(auditLogs.Object);
        context.Setup(value => value.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var handler = new GetGeneralLedgerQueryHandler(
            context.Object,
            new ReportAuditService(context.Object, user.Object));
        var result = await handler.Handle(
            new GetGeneralLedgerQuery
            {
                AccountId = bank.Id,
                StartDate = "2026-07-01",
                EndDate = "2026-07-31"
            },
            CancellationToken.None);

        result.Lines.Count.ShouldBe(2);
        result.Lines[0].EntryNumber.ShouldBe("OPENING BALANCE");
        result.Lines[0].RunningBalance.ShouldBe(1000m);
        result.Lines[1].Debit.ShouldBe(25m);
        result.Lines[1].RunningBalance.ShouldBe(1025m);
        result.Totals.Debit.ShouldBe(25m);
        result.Totals.Credit.ShouldBe(0m);
    }

    private static Account Account(int id, string code, AccountGroupType type) => new()
    {
        Id = id,
        Code = code,
        Name = code,
        IsActive = true,
        IsPostable = true,
        AccountGroup = new AccountGroup { Id = id, Code = code[..2], Name = code, Type = type }
    };

    private static JournalEntryLine Line(
        int entryId,
        int fiscalYearId,
        Account account,
        decimal debit,
        decimal credit,
        DateOnly date,
        string? sourceType = null,
        int? sourceId = null,
        string? sourceOperation = null,
        MoveEntryType entryType = MoveEntryType.Standard) => new()
    {
        JournalEntryId = entryId,
        AccountId = account.Id,
        Account = account,
        Debit = debit,
        Credit = credit,
        JournalEntry = new JournalEntry
        {
            Id = entryId,
            FiscalYearId = fiscalYearId,
            EntryStatus = EntryStatus.Posted,
            EntryType = entryType,
            DocumentDate = date,
            SourceType = sourceType,
            SourceId = sourceId,
            SourceOperation = sourceOperation
        }
    };
}
