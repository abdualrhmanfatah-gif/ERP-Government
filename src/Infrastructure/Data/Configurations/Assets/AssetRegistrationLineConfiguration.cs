using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ERP_Government.Infrastructure.Data.Configurations.Assets;

/// <summary>
/// data-model §5.2. <c>RecognizedCost</c> is the only gross amount and there is no
/// book-value column (FR-044, FR-045). Money is <c>decimal(23,2)</c> on both the
/// document and the base side while the asset rate keeps <c>decimal(23,10)</c>, so
/// the two sides of a conversion never meet at a rounding seam (research D1).
/// </summary>
public class AssetRegistrationLineConfiguration : IEntityTypeConfiguration<AssetRegistrationLine>
{
    public void Configure(EntityTypeBuilder<AssetRegistrationLine> builder)
    {
        builder.ToTable("AssetRegistrationLines");

        builder.HasKey(e => e.Id);

        builder.Property(e => e.DocumentNumber)
            .HasMaxLength(100);

        builder.Property(e => e.AcquisitionType)
            .HasConversion<int>()
            .IsRequired();

        builder.Property(e => e.PurchaseCost)
            .HasColumnType("decimal(23,2)");

        // DEP-043: سعر الوحدة قبل الكمية، والكمية المجمّدة وقت التنفيذ.
        builder.Property(e => e.UnitPrice)
            .HasColumnType("decimal(23,2)");

        builder.Property(e => e.Quantity)
            .HasDefaultValue(1)
            .IsRequired();

        builder.Property(e => e.AdditionalCosts)
            .HasColumnType("decimal(23,2)");

        builder.Property(e => e.MeasurementAmount)
            .HasColumnType("decimal(23,2)");

        builder.Property(e => e.ExchangeRate)
            .HasPrecision(23, 10);

        builder.Property(e => e.RecognizedCost)
            .HasColumnType("decimal(23,2)");

        builder.Property(e => e.AccumulatedDepreciation)
            .HasColumnType("decimal(23,2)");

        builder.Property(e => e.AccumulatedImpairment)
            .HasColumnType("decimal(23,2)");

        builder.Property(e => e.ResidualValueBaseAmount)
            .HasColumnType("decimal(23,2)");

        builder.Property(e => e.Notes)
            .HasMaxLength(2000);

        builder.Property(e => e.RowVersion)
            .IsRowVersion();

        builder.HasOne(e => e.AssetRegistration)
            .WithMany()
            .HasForeignKey(e => e.AssetOperationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.Asset)
            .WithMany()
            .HasForeignKey(e => e.AssetId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.SourceAssetReceiptLine)
            .WithMany()
            .HasForeignKey(e => e.SourceAssetReceiptLineId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.SourceCountLine)
            .WithMany()
            .HasForeignKey(e => e.SourceCountLineId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.Currency)
            .WithMany()
            .HasForeignKey(e => e.CurrencyId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.BaseCurrency)
            .WithMany()
            .HasForeignKey(e => e.BaseCurrencyId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.SourceParty)
            .WithMany()
            .HasForeignKey(e => e.SourcePartyId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(e => new { e.AssetOperationId, e.LineNumber })
            .IsUnique();

        builder.HasIndex(e => e.AssetOperationId);
        builder.HasIndex(e => e.AssetId);
        builder.HasIndex(e => e.SourceAssetReceiptLineId);
        builder.HasIndex(e => e.SourceCountLineId);
        builder.HasIndex(e => e.BaseCurrencyId);
        builder.HasIndex(e => e.CurrencyId);
    }
}
