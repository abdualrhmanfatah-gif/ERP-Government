using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ERP_Government.Infrastructure.Data.Configurations.Assets;

/// <summary>
/// data-model §4.2. No <c>Quantity</c> column is mapped: one line is one unit
/// (FR-025). Exactly one of the two source foreign keys is populated — enforced by
/// the handler (FR-026) and, for the shape, by the two filtered indexes below.
/// </summary>
public class AssetReceiptLineConfiguration : IEntityTypeConfiguration<AssetReceiptLine>
{
    public void Configure(EntityTypeBuilder<AssetReceiptLine> builder)
    {
        builder.ToTable("AssetReceiptLines");

        builder.HasKey(e => e.Id);

        builder.Property(e => e.Description)
            .HasMaxLength(500)
            .IsRequired();

        builder.Property(e => e.SerialNumber)
            .HasMaxLength(100);

        builder.Property(e => e.Condition)
            .HasConversion<int>();

        builder.Property(e => e.InspectionStatus)
            .HasConversion<int>()
            .IsRequired();

        builder.Property(e => e.RejectionReason)
            .HasMaxLength(1000);

        builder.Property(e => e.Notes)
            .HasMaxLength(2000);

        // The line reserves one unit, so it is a concurrency token like any other
        // mutable record (data-model §4.2).
        builder.Property(e => e.RowVersion)
            .IsRowVersion();

        builder.HasIndex(e => new { e.AssetOperationId, e.LineNumber })
            .IsUnique();

        builder.HasOne(e => e.AssetReceipt)
            .WithMany()
            .HasForeignKey(e => e.AssetOperationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.Asset)
            .WithMany()
            .HasForeignKey(e => e.AssetId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.SourceStockTransaction)
            .WithMany()
            .HasForeignKey(e => e.SourceStockTransactionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.SourcePurchaseOrderDetail)
            .WithMany()
            .HasForeignKey(e => e.SourcePurchaseOrderDetailId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.InspectedBy)
            .WithMany()
            .HasForeignKey(e => e.InspectedById)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(e => e.AssetOperationId);
        builder.HasIndex(e => e.SourceStockTransactionId);
        builder.HasIndex(e => e.SourcePurchaseOrderDetailId);
        builder.HasIndex(e => e.AssetId);
    }
}
