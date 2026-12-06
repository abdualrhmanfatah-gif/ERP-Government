using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Organization.Entities;
using ERP_Government.Domain.Security.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ERP_Government.Infrastructure.Data.Configurations.Assets;

/// <summary>
/// data-model §11.2. The line records the observation beside the system snapshot
/// and changes no value or custody (FR-090). The filtered unique index on
/// <c>(AssetOperationId, AssetId)</c> is the FR-086 duplicate-asset guard; a
/// registered asset may therefore appear at most once per count.
/// </summary>
public class AssetCountLineConfiguration : IEntityTypeConfiguration<AssetCountLine>
{
    public void Configure(EntityTypeBuilder<AssetCountLine> builder)
    {
        builder.ToTable("AssetCountLines");

        builder.HasKey(e => e.Id);

        builder.Property(e => e.UnregisteredDescription)
            .HasMaxLength(500);

        builder.Property(e => e.ObservedSerialNumber)
            .HasMaxLength(100);

        builder.Property(e => e.SystemCondition)
            .HasConversion<int>();

        builder.Property(e => e.PhysicalCondition)
            .HasConversion<int>();

        builder.Property(e => e.FoundState)
            .HasConversion<int>()
            .IsRequired();

        builder.Property(e => e.DiscrepancyNotes)
            .HasMaxLength(2000);

        builder.Property(e => e.RowVersion)
            .IsRowVersion();

        builder.HasOne(e => e.AssetCount)
            .WithMany()
            .HasForeignKey(e => e.AssetOperationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.Asset)
            .WithMany()
            .HasForeignKey(e => e.AssetId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.SystemLocation)
            .WithMany()
            .HasForeignKey(e => e.SystemLocationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.PhysicalLocation)
            .WithMany()
            .HasForeignKey(e => e.PhysicalLocationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Employee>()
            .WithMany()
            .HasForeignKey(e => e.SystemEmployeeId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Employee>()
            .WithMany()
            .HasForeignKey(e => e.PhysicalEmployeeId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<OrganizationalUnit>()
            .WithMany()
            .HasForeignKey(e => e.SystemDepartmentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<OrganizationalUnit>()
            .WithMany()
            .HasForeignKey(e => e.PhysicalDepartmentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(e => e.CountedById)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(e => new { e.AssetOperationId, e.LineNumber })
            .IsUnique();

        builder.HasIndex(e => new { e.AssetOperationId, e.AssetId })
            .IsUnique()
            .HasFilter("[AssetId] IS NOT NULL");

        builder.HasIndex(e => e.AssetOperationId);
        builder.HasIndex(e => e.AssetId);
        builder.HasIndex(e => e.PhysicalLocationId);
        builder.HasIndex(e => e.AssetRegistrationOperationId);
    }
}
