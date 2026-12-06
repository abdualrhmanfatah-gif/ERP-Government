using ERP_Government.Domain.Accounting.Entities;
using ERP_Government.Domain.Accounting.Enums;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.FinancialSettings.Entities;
using ERP_Government.Domain.FinancialSettings.Enums;
using ERP_Government.Infrastructure.Data;

namespace ERP_Government.Infrastructure.IntegrationTests.Infrastructure;

/// <summary>The minimal committed rows a system journal entry needs.</summary>
internal sealed record AccountingSeed(
    int CurrencyId,
    int DebitAccountId,
    int CreditAccountId,
    int FiscalYearId,
    int PeriodId,
    DateOnly DocumentDate);

/// <summary>Prerequisites for a link row in <c>AssetOperationJournalEntries</c>.</summary>
internal sealed record LinkSeed(
    int AssetOperationId,
    int JournalEntryId,
    long JournalEntryLineId,
    AccountingSeed Accounting);

/// <summary>
/// Seeds exactly what a test needs, through the real model, after the Respawn
/// wipe. Nothing is shared between tests: every call writes fresh rows into the
/// emptied database.
/// </summary>
internal static class TestDataSeeder
{
    public static readonly DateOnly DocumentDate = new(2026, 1, 15);

    public static async Task<AccountingSeed> SeedAccountingAsync()
    {
        await using var context = TestDatabase.CreateContext();

        var currency = new Currency
        {
            Code = "TST",
            Name = "Test Base Currency",
            Symbol = "T",
            IsBase = true,
        };
        var accountGroup = new AccountGroup
        {
            Code = "TST-GRP",
            Name = "Test Account Group",
            Type = AccountGroupType.Asset,
            NormalBalance = NormalBalanceType.Debit,
        };
        context.AddRange(currency, accountGroup);
        await context.SaveChangesAsync();

        var debitAccount = new Account
        {
            Code = "6001",
            Name = "Test Debit Account",
            AccountGroupId = accountGroup.Id,
            NormalBalance = NormalBalanceType.Debit,
        };
        var creditAccount = new Account
        {
            Code = "6002",
            Name = "Test Credit Account",
            AccountGroupId = accountGroup.Id,
            NormalBalance = NormalBalanceType.Debit,
        };
        var fiscalYear = new FiscalYear
        {
            Name = "2026",
            YearNumber = 2026,
            StartDate = new DateOnly(2026, 1, 1),
            EndDate = new DateOnly(2026, 12, 31),
            Status = FiscalYearStatus.Open,
            IsActive = true,
        };
        context.AddRange(debitAccount, creditAccount, fiscalYear);
        await context.SaveChangesAsync();

        var period = new FiscalPeriod
        {
            FiscalYearId = fiscalYear.Id,
            PeriodNumber = 1,
            Name = "2026-01",
            StartDate = new DateOnly(2026, 1, 1),
            EndDate = new DateOnly(2026, 1, 31),
            IsActive = true,
        };
        var sequence = new DocumentSequence
        {
            Name = "Journal Entry Sequence (test)",
            DocumentType = "JournalEntry",
            FiscalYearId = fiscalYear.Id,
            CurrentNumber = 0,
            ResetPolicy = ResetPolicy.Yearly,
            IsActive = true,
        };
        context.AddRange(period, sequence);
        await context.SaveChangesAsync();

        return new AccountingSeed(
            currency.Id,
            debitAccount.Id,
            creditAccount.Id,
            fiscalYear.Id,
            period.Id,
            DocumentDate);
    }

    /// <summary>
    /// A posted journal with one line plus an approved asset operation, so a link
    /// row's foreign keys have real targets. <c>AssetRegistrationLineId</c> has no
    /// foreign key yet (registrations arrive with US2), so no registration line is
    /// seeded.
    /// </summary>
    public static async Task<LinkSeed> SeedLinkTargetsAsync()
    {
        var accounting = await SeedAccountingAsync();

        await using var context = TestDatabase.CreateContext();

        var journal = new JournalEntry
        {
            EntryNumber = "TST-JE-1",
            DocumentDate = accounting.DocumentDate,
            PostingDate = accounting.DocumentDate,
            EntryStatus = EntryStatus.Posted,
            PeriodId = accounting.PeriodId,
            FiscalYearId = accounting.FiscalYearId,
            IsSystemGenerated = true,
            Narration = "Link-shape prerequisite",
        };
        context.JournalEntries.Add(journal);
        await context.SaveChangesAsync();

        var line = new JournalEntryLine
        {
            JournalEntryId = journal.Id,
            Sequence = 1,
            AccountId = accounting.DebitAccountId,
            CurrencyId = accounting.CurrencyId,
            ExchangeRate = 1,
            Debit = 1000,
            Credit = 0,
            Description = "Link-shape prerequisite line",
        };
        var operation = new AssetOperation
        {
            OperationNumber = "TST-OP-1",
            OperationType = AssetOperationType.Registration,
            OperationDate = accounting.DocumentDate,
            Status = AssetOperationStatus.Approved,
            FiscalPeriodId = accounting.PeriodId,
        };
        context.AddRange(line, operation);
        await context.SaveChangesAsync();

        return new LinkSeed(operation.Id, journal.Id, line.Id, accounting);
    }
}
