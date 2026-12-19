using ERP_Government.Domain.Payments.Entities;

namespace ERP_Government.Infrastructure.Data.Seeds;

/// <summary>
/// BankAccount seed data — 2 accounts. No stored balances: balances are computed live from JournalEntryLines.
/// </summary>
public static class BankAccountSeedData
{
    /// <summary>GL account codes from AccountSeedData, keyed by bank account number.</summary>
    private static readonly Dictionary<string, string> GlAccountCodeByNumber = new()
    {
        ["1234567890"] = "18211",
        ["0987654321"] = "18212",
    };

    public static string? GetGlAccountCode(string accountNumber) =>
        GlAccountCodeByNumber.GetValueOrDefault(accountNumber);

    public static List<BankAccount> GetBankAccounts() =>
    [
        new() { Name="حساب صندوق التقاعد - البنك المركزي", BankName="البنك المركزي", AccountNumber="1234567890", Iban="YE123456789012345678901234", CurrencyId=1, FundId=1, IsDefault=true, OpeningBalance=null },
        new() { Name="حساب صندوق الاستثمار - اليمن والكويت", BankName="بنك اليمن والكويت", AccountNumber="0987654321", Iban="YE98765432109876543210987", CurrencyId=1, FundId=2, IsDefault=false, OpeningBalance=null },
    ];
}
