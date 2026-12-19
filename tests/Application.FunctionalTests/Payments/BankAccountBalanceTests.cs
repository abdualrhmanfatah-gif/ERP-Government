using ERP_Government.Application.Common.Security;
using ERP_Government.Application.FunctionalTests.Assets;
using ERP_Government.Application.Payments.Queries.BankAccounts.GetBankAccountById;
using ERP_Government.Application.Payments.Queries.BankAccounts.GetBankAccounts;
using ERP_Government.Domain.Accounting.Entities;
using ERP_Government.Domain.Accounting.Enums;
using ERP_Government.Domain.FinancialSettings.Entities;
using ERP_Government.Domain.FinancialSettings.Enums;
using ERP_Government.Domain.Payments.Entities;
using ERP_Government.Infrastructure.Data;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.FunctionalTests.Payments;

/// <summary>
/// DEP-026: bank account balances are computed live from posted JournalEntryLines,
/// never read from a stored balance column.
/// </summary>
[TestFixture]
public class BankAccountBalanceTests : TestBase
{
    private static readonly DateOnly DocumentDate = new(2026, 1, 15);

    private int _bankAccountId;

    [SetUp]
    public async Task SeedTestData()
    {
        AssetTestFixtures.ResetPreparedUsers();
        await AssetTestFixtures.RunAsUserWithPermissionsAsync(
            "balance.test@local", PermissionCodes.BankAccountsView);

        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var currency = new Currency { Code = "YER-BAL", Name = "ريال", IsBase = true, IsActive = true };
        context.Currencies.Add(currency);

        var year = new FiscalYear
        {
            Name = "سنة اختبار الأرصدة",
            YearNumber = 2026,
            StartDate = new DateOnly(2026, 1, 1),
            EndDate = new DateOnly(2026, 12, 31),
            Status = FiscalYearStatus.Open,
            IsActive = true
        };
        context.FiscalYears.Add(year);
        await context.SaveChangesAsync();

        var period = new FiscalPeriod
        {
            FiscalYearId = year.Id,
            PeriodNumber = 1,
            Name = "يناير 2026",
            StartDate = new DateOnly(2026, 1, 1),
            EndDate = new DateOnly(2026, 1, 31),
            IsActive = true
        };
        context.FiscalPeriods.Add(period);

        var group = new AccountGroup
        {
            Code = "AG-BAL",
            Name = "مجموعة اختبار الأرصدة",
            Type = AccountGroupType.Asset,
            NormalBalance = NormalBalanceType.Debit,
            IsActive = true
        };
        context.AccountGroups.Add(group);
        await context.SaveChangesAsync();

        var glAccount = new Account
        {
            Code = "18211-BAL",
            Name = "حساب البنك",
            AccountGroupId = group.Id,
            NormalBalance = NormalBalanceType.Debit,
            IsPostable = true,
            IsActive = true
        };
        var contraAccount = new Account
        {
            Code = "28000-BAL",
            Name = "حساب مقابل",
            AccountGroupId = group.Id,
            NormalBalance = NormalBalanceType.Credit,
            IsPostable = true,
            IsActive = true
        };
        context.Accounts.AddRange(glAccount, contraAccount);
        await context.SaveChangesAsync();

        var bankAccount = new BankAccount
        {
            Name = "حساب اختبار الأرصدة",
            BankName = "بنك الاختبار",
            AccountNumber = "BAL-1",
            CurrencyId = currency.Id,
            GlAccountId = glAccount.Id,
            OpeningBalance = 100m,
            IsActive = true
        };
        context.BankAccounts.Add(bankAccount);
        await context.SaveChangesAsync();
        _bankAccountId = bankAccount.Id;

        // Opening entry: +50 on the bank GL account.
        context.JournalEntries.Add(Entry("JE-BAL-OPEN", EntryStatus.Posted, MoveEntryType.Opening,
            year.Id, period.Id, currency.Id, glAccount.Id, contraAccount.Id, 50m, creditToGl: false));
        // Standard posted payment: -20 on the bank GL account.
        context.JournalEntries.Add(Entry("JE-BAL-STD", EntryStatus.Posted, MoveEntryType.Standard,
            year.Id, period.Id, currency.Id, glAccount.Id, contraAccount.Id, 20m, creditToGl: true));
        // Draft entry must never affect balances.
        context.JournalEntries.Add(Entry("JE-BAL-DRAFT", EntryStatus.Draft, MoveEntryType.Standard,
            year.Id, period.Id, currency.Id, glAccount.Id, contraAccount.Id, 999m, creditToGl: false));
        await context.SaveChangesAsync();
    }

    [Test]
    public async Task Detail_reads_opening_and_current_balance_from_posted_lines()
    {
        var result = await TestApp.SendAsync(new GetBankAccountByIdQuery { Id = _bankAccountId });

        result.Succeeded.ShouldBeTrue($"{result.Code}: {string.Join(", ", result.Errors)}");
        result.Value!.OpeningBalance.ShouldBe(150m); // 100 entered + 50 posted opening
        result.Value.CurrentBalance.ShouldBe(130m); // 100 + 50 - 20 (draft ignored)
    }

    [Test]
    public async Task List_uses_the_same_live_balances()
    {
        var accounts = await TestApp.SendAsync(new GetBankAccountsQuery());

        var account = accounts.Single(a => a.Id == _bankAccountId);
        account.OpeningBalance.ShouldBe(150m);
        account.CurrentBalance.ShouldBe(130m);
    }

    private static JournalEntry Entry(
        string number,
        EntryStatus status,
        MoveEntryType type,
        int fiscalYearId,
        int periodId,
        int currencyId,
        int glAccountId,
        int contraAccountId,
        decimal amount,
        bool creditToGl) => new()
    {
        EntryNumber = number,
        DocumentDate = DocumentDate,
        EntryStatus = status,
        EntryType = type,
        FiscalYearId = fiscalYearId,
        PeriodId = periodId,
        Lines =
        [
            new JournalEntryLine
            {
                Sequence = 1,
                AccountId = glAccountId,
                CurrencyId = currencyId,
                Debit = creditToGl ? 0m : amount,
                Credit = creditToGl ? amount : 0m
            },
            new JournalEntryLine
            {
                Sequence = 2,
                AccountId = contraAccountId,
                CurrencyId = currencyId,
                Debit = creditToGl ? amount : 0m,
                Credit = creditToGl ? 0m : amount
            }
        ]
    };
}
