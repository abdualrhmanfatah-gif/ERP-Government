namespace ERP_Government.Domain.Accounting.Entities;

/// <summary>
/// لقطة ترحيل ثابتة تُكتب ذريًا مع Posted — تمنع إعادة حل أسعار الصرف.
/// </summary>
public class PostingSnapshot
{
    public int SchemaVersion { get; set; } = 1;
    public int BaseCurrencyId { get; set; }
    public DateOnly EffectiveDate { get; set; }
    public List<PostingSnapshotLine> Lines { get; set; } = new();
}

public class PostingSnapshotLine
{
    public long JournalEntryLineId { get; set; }
    public int? CurrencyId { get; set; }
    public decimal OriginalAmount { get; set; }
    public int BaseCurrencyId { get; set; }
    public decimal ExchangeRate { get; set; }
    public DateOnly ExchangeRateDate { get; set; }
    public decimal BaseAmount { get; set; }
}
