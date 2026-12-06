using ERP_Government.Domain.FinancialSettings.Entities;
using ERP_Government.Domain.FinancialSettings.Enums;

namespace ERP_Government.Infrastructure.Data.Seeds;

/// <summary>
/// ExchangeRate seed data — 3 rate rows (YER base). Rates are zeroed:
/// the seed carries no financial figures — enter real rates before using
/// non-base currencies.
/// </summary>
public static class ExchangeRateSeedData
{
    public static List<ExchangeRate> GetExchangeRates() =>
    [
        new() { BaseCurrencyId=1, CurrencyId=2, RateDate=new DateOnly(2026,1,1), RateType=ExchangeRateType.Official, Rate=0.00m },
        new() { BaseCurrencyId=1, CurrencyId=3, RateDate=new DateOnly(2026,1,1), RateType=ExchangeRateType.Official, Rate=0.00m },
        new() { BaseCurrencyId=2, CurrencyId=3, RateDate=new DateOnly(2026,1,1), RateType=ExchangeRateType.Official, Rate=0.00m },
    ];
}
