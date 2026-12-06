using ERP_Government.Domain.Assets.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ERP_Government.Infrastructure.Data.Configurations.Assets;

public class AssetGroupConfiguration : IEntityTypeConfiguration<AssetGroup>
{
    public void Configure(EntityTypeBuilder<AssetGroup> builder)
    {
        builder.ToTable("AssetGroups");

        builder.HasKey(e => e.Id);

        builder.Property(e => e.Code)
            .HasMaxLength(50)
            .IsRequired();

        builder.Property(e => e.Name)
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(e => e.Description)
            .HasMaxLength(1000);

        builder.Property(e => e.DepreciationMethod)
            .HasConversion<int>()
            .IsRequired();

        builder.Property(e => e.AssetCategory)
            .HasMaxLength(50)
            .IsRequired();

        // decimal(18,10) so a group default and an applied line value are directly
        // comparable (data-model §2.2).
        builder.Property(e => e.DepreciationRate)
            .HasColumnType("decimal(18,10)");

        builder.Property(e => e.ResidualValuePercentage)
            .HasColumnType("decimal(5,2)");

        builder.Property(e => e.RowVersion)
            .IsRowVersion();

        builder.HasIndex(e => e.Code)
            .IsUnique();

        builder.HasOne(e => e.ParentAssetGroup)
            .WithMany()
            .HasForeignKey(e => e.ParentAssetGroupId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.AssetAccount)
            .WithMany()
            .HasForeignKey(e => e.AssetAccountId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.AccumulatedDepreciationAccount)
            .WithMany()
            .HasForeignKey(e => e.AccumulatedDepreciationAccountId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.DepreciationExpenseAccount)
            .WithMany()
            .HasForeignKey(e => e.DepreciationExpenseAccountId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.DisposalAccount)
            .WithMany()
            .HasForeignKey(e => e.DisposalAccountId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.AccumulatedImpairmentAccount)
            .WithMany()
            .HasForeignKey(e => e.AccumulatedImpairmentAccountId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(e => e.AssetAccountId);
        builder.HasIndex(e => e.AccumulatedDepreciationAccountId);
        builder.HasIndex(e => e.DepreciationExpenseAccountId);
        builder.HasIndex(e => e.DisposalAccountId);
        builder.HasIndex(e => e.AccumulatedImpairmentAccountId);
    }
}
