using ERP_Government.Domain.Assets.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ERP_Government.Infrastructure.Data.Configurations.Assets;

/// <summary>
/// data-model §6.1. The primary key is the operation id: number, status, reason,
/// and notes are not repeated here (FR-051). The header carries no custody
/// dimension — a transfer moves dimensions per line (FR-052).
/// </summary>
public class AssetTransferConfiguration : IEntityTypeConfiguration<AssetTransfer>
{
    public void Configure(EntityTypeBuilder<AssetTransfer> builder)
    {
        builder.ToTable("AssetTransfers");

        builder.HasKey(e => e.AssetOperationId);

        builder.Ignore(e => e.Id);

        builder.HasOne(e => e.AssetOperation)
            .WithOne()
            .HasForeignKey<AssetTransfer>(e => e.AssetOperationId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
