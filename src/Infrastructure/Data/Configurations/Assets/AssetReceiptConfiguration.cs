using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ERP_Government.Infrastructure.Data.Configurations.Assets;

/// <summary>
/// data-model §4.1. The primary key is the operation id, so the header and its
/// <c>AssetOperation</c> row are one record, not two that can drift.
/// </summary>
public class AssetReceiptConfiguration : IEntityTypeConfiguration<AssetReceipt>
{
    public void Configure(EntityTypeBuilder<AssetReceipt> builder)
    {
        builder.ToTable("AssetReceipts");

        builder.HasKey(e => e.AssetOperationId);

        builder.Property(e => e.SourceType)
            .HasConversion<int>()
            .IsRequired();

        builder.Property(e => e.HandoverReference)
            .HasMaxLength(100);

        builder.Ignore(e => e.Id);

        builder.HasOne(e => e.AssetOperation)
            .WithOne()
            .HasForeignKey<AssetReceipt>(e => e.AssetOperationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.SourcePurchaseOrder)
            .WithMany()
            .HasForeignKey(e => e.SourcePurchaseOrderId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.SourceParty)
            .WithMany()
            .HasForeignKey(e => e.SourcePartyId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.Location)
            .WithMany()
            .HasForeignKey(e => e.LocationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.ReceivedByEmployee)
            .WithMany()
            .HasForeignKey(e => e.ReceivedByEmployeeId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(e => e.SourcePurchaseOrderId);
        builder.HasIndex(e => e.SourcePartyId);
        builder.HasIndex(e => e.LocationId);
        builder.HasIndex(e => e.ReceivedByEmployeeId);
    }
}
