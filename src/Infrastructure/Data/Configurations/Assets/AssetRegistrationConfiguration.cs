using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ERP_Government.Infrastructure.Data.Configurations.Assets;

/// <summary>
/// data-model §5.1. The primary key is the operation id, so the header and its
/// <c>AssetOperation</c> row are one record. The counter account that an
/// entry-producing registration credits is indexed because it is the account the
/// ledger is queried by (FR-037).
/// </summary>
public class AssetRegistrationConfiguration : IEntityTypeConfiguration<AssetRegistration>
{
    public void Configure(EntityTypeBuilder<AssetRegistration> builder)
    {
        builder.ToTable("AssetRegistrations");

        builder.HasKey(e => e.AssetOperationId);

        builder.Ignore(e => e.Id);

        builder.Property(e => e.SourceType)
            .HasConversion<int>()
            .IsRequired();

        builder.Property(e => e.AccountingMode)
            .HasConversion<int>()
            .IsRequired();

        builder.Property(e => e.DocumentNumber)
            .HasMaxLength(100);

        builder.HasOne(e => e.AssetOperation)
            .WithOne()
            .HasForeignKey<AssetRegistration>(e => e.AssetOperationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.CounterAccount)
            .WithMany()
            .HasForeignKey(e => e.CounterAccountId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(e => e.CounterAccountId);
        builder.HasIndex(e => e.DocumentNumber);
    }
}
