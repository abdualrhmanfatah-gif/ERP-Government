using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ERP_Government.Infrastructure.Data.Configurations.Assets;

/// <summary>
/// data-model §10.1. The primary key is the operation id: number, status, and
/// fiscal period are not repeated here (FR-077).
/// </summary>
public class AssetDepreciationRunConfiguration : IEntityTypeConfiguration<AssetDepreciationRun>
{
    public void Configure(EntityTypeBuilder<AssetDepreciationRun> builder)
    {
        builder.ToTable("AssetDepreciationRuns");

        builder.HasKey(e => e.AssetOperationId);

        builder.Ignore(e => e.Id);

        builder.Property(e => e.MissedPeriodsPolicy)
            .HasConversion<int>();

        builder.HasOne(e => e.AssetOperation)
            .WithOne()
            .HasForeignKey<AssetDepreciationRun>(e => e.AssetOperationId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
