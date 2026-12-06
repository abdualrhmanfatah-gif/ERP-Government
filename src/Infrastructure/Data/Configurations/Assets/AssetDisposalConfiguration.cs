using ERP_Government.Domain.Assets.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ERP_Government.Infrastructure.Data.Configurations.Assets;

/// <summary>
/// data-model §7.1. The primary key is the operation id; the mandatory decision
/// reference is the only column this header adds (FR-056).
/// </summary>
public class AssetDisposalConfiguration : IEntityTypeConfiguration<AssetDisposal>
{
    public void Configure(EntityTypeBuilder<AssetDisposal> builder)
    {
        builder.ToTable("AssetDisposals");

        builder.HasKey(e => e.AssetOperationId);

        builder.Ignore(e => e.Id);

        builder.Property(e => e.DecisionReference)
            .HasMaxLength(100)
            .IsRequired();

        builder.HasOne(e => e.AssetOperation)
            .WithOne()
            .HasForeignKey<AssetDisposal>(e => e.AssetOperationId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
