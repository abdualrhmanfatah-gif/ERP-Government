using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ERP_Government.Infrastructure.Data.Configurations.Assets;

/// <summary>
/// data-model §8.1. The primary key is the operation id: number, status, and
/// fiscal period are not repeated here (FR-064). The group reference is
/// Restrict — a group backing an existing revaluation cannot be deleted (FR-106).
/// </summary>
public class AssetRevaluationConfiguration : IEntityTypeConfiguration<AssetRevaluation>
{
    public void Configure(EntityTypeBuilder<AssetRevaluation> builder)
    {
        builder.ToTable("AssetRevaluations");

        builder.HasKey(e => e.AssetOperationId);

        builder.Ignore(e => e.Id);

        builder.Property(e => e.MeasurementBasis)
            .HasConversion<int>()
            .IsRequired();

        builder.Property(e => e.AccumulatedAmountsTreatment)
            .HasConversion<int>()
            .IsRequired();

        builder.Property(e => e.AppraiserName)
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(e => e.ReportNumber)
            .HasMaxLength(100)
            .IsRequired();

        builder.HasIndex(e => e.AssetGroupId);

        builder.HasOne(e => e.AssetOperation)
            .WithOne()
            .HasForeignKey<AssetRevaluation>(e => e.AssetOperationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.AssetGroup)
            .WithMany()
            .HasForeignKey(e => e.AssetGroupId)
            .OnDelete(DeleteBehavior.Restrict)
            .IsRequired();
    }
}
