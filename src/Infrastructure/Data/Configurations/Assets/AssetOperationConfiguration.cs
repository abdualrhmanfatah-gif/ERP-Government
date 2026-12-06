using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ERP_Government.Infrastructure.Data.Configurations.Assets;

public class AssetOperationConfiguration : IEntityTypeConfiguration<AssetOperation>
{
    public void Configure(EntityTypeBuilder<AssetOperation> builder)
    {
        builder.ToTable("AssetOperations");

        builder.HasKey(e => e.Id);

        builder.Property(e => e.OperationNumber)
            .HasMaxLength(50)
            .IsRequired();

        builder.Property(e => e.OperationType)
            .HasConversion<int>()
            .IsRequired();

        builder.Property(e => e.Status)
            .HasConversion<int>()
            .IsRequired();

        builder.Property(e => e.Reason)
            .HasMaxLength(1000);

        builder.Property(e => e.Notes)
            .HasMaxLength(2000);

        builder.Property(e => e.RowVersion)
            .IsRowVersion();

        // One reversal per original. Filtered so any number of non-reversing
        // operations may carry a null ReversalOfOperationId.
        builder.HasIndex(e => e.ReversalOfOperationId)
            .IsUnique()
            .HasFilter("[ReversalOfOperationId] IS NOT NULL");

        builder.HasIndex(e => e.OperationNumber)
            .IsUnique();

        builder.HasIndex(e => new { e.Status, e.OperationDate });

        builder.HasIndex(e => e.FiscalPeriodId);
        builder.HasIndex(e => e.SourceOperationId);
        builder.HasIndex(e => e.ApprovedById);
        builder.HasIndex(e => e.ExecutedById);

        builder.HasOne(e => e.FiscalPeriod)
            .WithMany()
            .HasForeignKey(e => e.FiscalPeriodId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.SourceOperation)
            .WithMany()
            .HasForeignKey(e => e.SourceOperationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.ReversalOfOperation)
            .WithMany()
            .HasForeignKey(e => e.ReversalOfOperationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.ApprovedBy)
            .WithMany()
            .HasForeignKey(e => e.ApprovedById)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.ExecutedBy)
            .WithMany()
            .HasForeignKey(e => e.ExecutedById)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Ignore(e => e.DomainEvents);
    }
}
