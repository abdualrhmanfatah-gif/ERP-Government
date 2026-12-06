using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ERP_Government.Infrastructure.Data.Configurations.Assets;

/// <summary>
/// data-model §11.1. The primary key is the operation id, so the count header and
/// its <c>AssetOperation</c> row are one record. There is no status column and no
/// row version of its own: count progress is the operation's status plus the
/// timestamps below (FR-013, D7).
/// </summary>
public class AssetCountConfiguration : IEntityTypeConfiguration<AssetCount>
{
    public void Configure(EntityTypeBuilder<AssetCount> builder)
    {
        builder.ToTable("AssetCounts");

        builder.HasKey(e => e.AssetOperationId);

        builder.Ignore(e => e.Id);

        builder.Property(e => e.CountType)
            .HasConversion<int>()
            .IsRequired();

        builder.Property(e => e.ResolvedScopeLabel)
            .HasMaxLength(500)
            .IsRequired();

        builder.HasOne(e => e.AssetOperation)
            .WithOne()
            .HasForeignKey<AssetCount>(e => e.AssetOperationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.Location)
            .WithMany()
            .HasForeignKey(e => e.LocationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.Department)
            .WithMany()
            .HasForeignKey(e => e.DepartmentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.ReviewedBy)
            .WithMany()
            .HasForeignKey(e => e.ReviewedById)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(e => e.LocationId);
        builder.HasIndex(e => e.DepartmentId);
        builder.HasIndex(e => e.ReviewedById);
    }
}
