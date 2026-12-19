using ERP_Government.Domain.Inventory.Entities;

namespace ERP_Government.Infrastructure.Data.Configurations.Inventory;

public class StockIssueConfiguration : IEntityTypeConfiguration<StockIssue>
{
    public void Configure(EntityTypeBuilder<StockIssue> builder)
    {
        builder.ToTable("StockIssues");

        builder.HasKey(e => e.Id);

        builder.Property(e => e.IssueNumber)
            .IsRequired()
            .HasMaxLength(50);

        builder.HasIndex(e => e.IssueNumber)
            .IsUnique();

        builder.Property(e => e.IssueDate)
            .IsRequired();

        builder.Property(e => e.Notes)
            .HasMaxLength(500);

        builder.HasOne(e => e.Warehouse)
            .WithMany()
            .HasForeignKey(e => e.WarehouseId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.Location)
            .WithMany()
            .HasForeignKey(e => e.LocationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Property(e => e.RowVersion)
            .IsRowVersion();
    }
}