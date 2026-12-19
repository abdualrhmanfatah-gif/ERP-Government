using ERP_Government.Application.Accounting.Reports.CashFlowStatement;
using ERP_Government.Application.Accounting.Reports.Common;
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
public class GetCashFlowStatementOpeningBalanceTests
{
    [Test]
    public async Task Handle_OfficialOpeningIsOpeningCashAndNotCashFlowActivity()
    {
        var context = new Mock<IApplicationDbContext>();
        var user = new Mock<IUser>();
        user.Setup(value => value.Id).Returns(7);
        var cash = Account(1, "18211", AccountGroupType.Asset);
        var capital = Account(2, "2111", AccountGroupType.Equity);
        var revenue = Account(3, "41421", AccountGroupType.Revenue);
        var expense = Account(4, "3111", AccountGroupType.Expense);
        var lines = new List<JournalEntryLine>
        {
            Line(1, 1, cash, 150m, 0m, new DateOnly(2025, 1, 1)),
            Line(1, 1, capital, 0m, 150m, new DateOnly(2025, 1, 1)),
            Line(2, 2, cash, 150m, 0m, new DateOnly(2026, 1, 1), "YearOpening", 2, "Create", MoveEntryType.Opening),
            Line(2, 2, capital, 0m, 150m, new DateOnly(2026, 1, 1), "YearOpening", 2, "Create", MoveEntryType.Opening),
            Line(3, 2, expense, 10m, 0m, new DateOnly(2026, 2, 1)),
            Line(3, 2, cash, 0m, 10m, new DateOnly(2026, 2, 1)),
            Line(4, 2, cash, 5m, 0m, new DateOnly(2026, 3, 1)),
            Line(4, 2, revenue, 0m, 5m, new DateOnly(2026, 3, 1)),
        };
        context.Setup(value => value.Accounts)
            .Returns(new[] { cash, capital, revenue, expense }.AsQueryable().BuildMockForAsync<Account>().Object);
        context.Setup(value => value.JournalEntryLines)
            .Returns(lines.AsQueryable().BuildMockForAsync<JournalEntryLine>().Object);
        var auditLogs = new Mock<DbSet<SecurityAuditLog>>();
        auditLogs.Setup(value => value.Add(It.IsAny<SecurityAuditLog>()));
        context.Setup(value => value.SecurityAuditLogs).Returns(auditLogs.Object);
        context.Setup(value => value.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var handler = new GetCashFlowStatementQueryHandler(
            context.Object,
            new ReportAuditService(context.Object, user.Object));
        var result = await handler.Handle(
            new GetCashFlowStatementQuery
            {
                StartDate = "2026-01-01",
                EndDate = "2026-12-31"
            },
            CancellationToken.None);

        result.StartDate.ShouldBe(new DateOnly(2026, 1, 1));
        result.OpeningCash.ShouldBe(150m);
        result.NetChange.ShouldBe(-5m);
        result.ClosingCash.ShouldBe(145m);
        result.Reconciled.ShouldBeTrue();
        result.Financing.Items.ShouldBeEmpty();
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
