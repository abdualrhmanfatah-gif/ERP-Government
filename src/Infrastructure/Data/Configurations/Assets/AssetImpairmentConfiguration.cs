using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ERP_Government.Infrastructure.Data.Configurations.Assets;

/// <summary>
/// data-model §9.1. The primary key is the operation id (FR-070); the header's
/// action decides the direction of every line it carries.
/// </summary>
public class AssetImpairmentConfiguration : IEntityTypeConfiguration<AssetImpairment>
{
    public void Configure(EntityTypeBuilder<AssetImpairment> builder)
    {
        builder.ToTable("AssetImpairments");

        builder.HasKey(e => e.AssetOperationId);

        builder.Ignore(e => e.Id);

        builder.Property(e => e.ImpairmentAction)
            .HasConversion<int>()
            .IsRequired();

        builder.Property(e => e.AssessmentBasis)
            .HasConversion<int>()
            .IsRequired();

        builder.Property(e => e.AssessorName)
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(e => e.ReportNumber)
            .HasMaxLength(100)
            .IsRequired();

        builder.HasOne(e => e.AssetOperation)
            .WithOne()
            .HasForeignKey<AssetImpairment>(e => e.AssetOperationId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
