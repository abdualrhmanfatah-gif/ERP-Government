using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ERP_Government.Infrastructure.Data.Configurations.Assets;

/// <summary>
/// The asset card holds no financial balance (FR-005, FR-016): gross cost,
/// accumulators, and carrying amount are derived from the operation lines, so this
/// configuration deliberately declares no amount, currency, or exchange-rate
/// column. The card's only money-adjacent inputs are the group link (for the
/// useful-life default) and the receipt-derived <see cref="Asset.ItemId"/>.
/// </summary>
public class AssetConfiguration : IEntityTypeConfiguration<Asset>
{
    public const string QuantityPositiveConstraint = "CK_Assets_QuantityPositive";

    public const string QuantityPositiveSql = "([Quantity] > 0)";

    public void Configure(EntityTypeBuilder<Asset> builder)
    {
        builder.ToTable("Assets", t =>
        {
            t.HasCheckConstraint(QuantityPositiveConstraint, QuantityPositiveSql);
        });

        builder.HasKey(e => e.Id);

        builder.Property(e => e.Code)
            .HasMaxLength(50)
            .IsRequired();

        builder.Property(e => e.Name)
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(e => e.Description)
            .HasMaxLength(2000);

        builder.Property(e => e.Status)
            .HasConversion<int>()
            .IsRequired();

        builder.Property(e => e.Condition)
            .HasConversion<int>();

        builder.Property(e => e.AssetTag)
            .HasMaxLength(100);

        builder.Property(e => e.Barcode)
            .HasMaxLength(100);

        builder.Property(e => e.SerialNumber)
            .HasMaxLength(100);

        builder.Property(e => e.Quantity)
            .HasDefaultValue(1)
            .IsRequired();

        builder.Property(e => e.Notes)
            .HasMaxLength(2000);

        builder.Property(e => e.RowVersion)
            .IsRowVersion();

        builder.HasIndex(e => e.Code)
            .IsUnique();

        builder.HasIndex(e => e.AssetTag)
            .IsUnique()
            .HasFilter("[AssetTag] IS NOT NULL");

        builder.HasIndex(e => e.Barcode)
            .IsUnique()
            .HasFilter("[Barcode] IS NOT NULL");

        // Not globally unique (data-model §2.1): a serial may repeat across groups.
        builder.HasIndex(e => e.SerialNumber);

        builder.HasOne(e => e.AssetGroup)
            .WithMany()
            .HasForeignKey(e => e.AssetGroupId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.Item)
            .WithMany()
            .HasForeignKey(e => e.ItemId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.Location)
            .WithMany()
            .HasForeignKey(e => e.LocationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.Employee)
            .WithMany()
            .HasForeignKey(e => e.EmployeeId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.Department)
            .WithMany()
            .HasForeignKey(e => e.DepartmentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(e => e.AssetGroupId);
        builder.HasIndex(e => e.ItemId);
        builder.HasIndex(e => e.LocationId);
        builder.HasIndex(e => e.EmployeeId);
        builder.HasIndex(e => e.DepartmentId);
        builder.HasIndex(e => e.Status);
    }
}
