using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Inventory.Entities;
using ERP_Government.Domain.Organization.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ERP_Government.Infrastructure.Data.Configurations.Assets;

/// <summary>
/// data-model §6.2. The six custody foreign keys are all Restrict: a location,
/// employee, or department behind an existing transfer cannot be deleted
/// (FR-106). There is deliberately no amount or currency column (FR-055), and
/// the line number is unique with its operation.
/// </summary>
public class AssetTransferLineConfiguration : IEntityTypeConfiguration<AssetTransferLine>
{
    public void Configure(EntityTypeBuilder<AssetTransferLine> builder)
    {
        builder.ToTable("AssetTransferLines");

        builder.HasKey(e => e.Id);

        builder.Property(e => e.Notes)
            .HasMaxLength(2000);

        builder.Property(e => e.RowVersion)
            .IsRowVersion();

        builder.HasIndex(e => new { e.AssetOperationId, e.LineNumber })
            .IsUnique();

        builder.HasIndex(e => e.AssetId);

        builder.HasOne(e => e.AssetTransfer)
            .WithMany(x => x.Lines)
            .HasForeignKey(e => e.AssetOperationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.Asset)
            .WithMany()
            .HasForeignKey(e => e.AssetId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Location>()
            .WithMany()
            .HasForeignKey(e => e.FromLocationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Location>()
            .WithMany()
            .HasForeignKey(e => e.ToLocationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Employee>()
            .WithMany()
            .HasForeignKey(e => e.FromEmployeeId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Employee>()
            .WithMany()
            .HasForeignKey(e => e.ToEmployeeId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<OrganizationalUnit>()
            .WithMany()
            .HasForeignKey(e => e.FromDepartmentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<OrganizationalUnit>()
            .WithMany()
            .HasForeignKey(e => e.ToDepartmentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(e => e.FromLocationId);
        builder.HasIndex(e => e.ToLocationId);
        builder.HasIndex(e => e.FromEmployeeId);
        builder.HasIndex(e => e.ToEmployeeId);
        builder.HasIndex(e => e.FromDepartmentId);
        builder.HasIndex(e => e.ToDepartmentId);
    }
}
