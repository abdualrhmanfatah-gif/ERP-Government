using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.FinancialSettings.Entities;
using ERP_Government.Domain.Parties.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ERP_Government.Infrastructure.Data.Configurations.Assets;

/// <summary>
/// data-model §7.2. The double-deduction guard is enforced in the database as
/// well as in the handler: <c>GainOrLoss</c> always equals
/// <c>SaleProceedsBase − DisposalCostBase − BookValueAtDisposal</c> (FR-059,
/// FR-060a), and every stock column stays non-negative (FR-103).
/// </summary>
public class AssetDisposalLineConfiguration : IEntityTypeConfiguration<AssetDisposalLine>
{
    public const string GainOrLossConstraint = "CK_AssetDisposalLines_GainOrLoss";

    public const string GainOrLossSql =
        "([GainOrLoss] = [SaleProceedsBase] - [DisposalCostBase] - [BookValueAtDisposal])";

    public const string AccumNotNegativeConstraint = "CK_AssetDisposalLines_AccumNotNegative";

    public const string AccumNotNegativeSql =
        "([GrossAmountAtDisposal] >= 0 AND [AccumulatedDepreciationAtDisposal] >= 0"
        + " AND [AccumulatedImpairmentAtDisposal] >= 0 AND [DisposalCostBase] >= 0"
        + " AND [SaleProceedsBase] >= 0)";

    public void Configure(EntityTypeBuilder<AssetDisposalLine> builder)
    {
        builder.ToTable("AssetDisposalLines", t =>
        {
            t.HasCheckConstraint(GainOrLossConstraint, GainOrLossSql);
            t.HasCheckConstraint(AccumNotNegativeConstraint, AccumNotNegativeSql);
        });

        builder.HasKey(e => e.Id);

        builder.Property(e => e.DisposalMethod)
            .HasConversion<int>()
            .IsRequired();

        builder.Property(e => e.GrossAmountAtDisposal)
            .HasColumnType("decimal(23,2)");

        builder.Property(e => e.AccumulatedDepreciationAtDisposal)
            .HasColumnType("decimal(23,2)");

        builder.Property(e => e.AccumulatedImpairmentAtDisposal)
            .HasColumnType("decimal(23,2)");

        builder.Property(e => e.BookValueAtDisposal)
            .HasColumnType("decimal(23,2)");

        builder.Property(e => e.SaleProceeds)
            .HasColumnType("decimal(23,2)");

        builder.Property(e => e.ExchangeRateToBase)
            .HasColumnType("decimal(23,10)");

        builder.Property(e => e.SaleProceedsBase)
            .HasColumnType("decimal(23,2)");

        builder.Property(e => e.DisposalCostBase)
            .HasColumnType("decimal(23,2)");

        builder.Property(e => e.NetProceedsBase)
            .HasColumnType("decimal(23,2)");

        builder.Property(e => e.GainOrLoss)
            .HasColumnType("decimal(23,2)");

        builder.Property(e => e.ExclusionDocumentReference)
            .HasMaxLength(100);

        builder.Property(e => e.Notes)
            .HasMaxLength(2000);

        builder.Property(e => e.RowVersion)
            .IsRowVersion();

        builder.HasIndex(e => new { e.AssetOperationId, e.LineNumber })
            .IsUnique();

        builder.HasIndex(e => e.AssetId);

        builder.HasOne(e => e.AssetDisposal)
            .WithMany(x => x.Lines)
            .HasForeignKey(e => e.AssetOperationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.Asset)
            .WithMany()
            .HasForeignKey(e => e.AssetId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Party>()
            .WithMany()
            .HasForeignKey(e => e.RecipientPartyId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Currency>()
            .WithMany()
            .HasForeignKey(e => e.SaleCurrencyId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(e => e.RecipientPartyId);
        builder.HasIndex(e => e.SaleCurrencyId);
    }
}
