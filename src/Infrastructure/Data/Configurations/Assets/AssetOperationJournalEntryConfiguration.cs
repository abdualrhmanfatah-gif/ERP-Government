using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ERP_Government.Infrastructure.Data.Configurations.Assets;

/// <summary>
/// data-model §12.1. The link-shape constraint is expressed as <em>one</em>
/// constraint with two <c>OR</c>-joined branches rather than two single-shape
/// constraints: a produced row violates the allocation branch and an allocation row
/// violates the produced branch, so two independent constraints of that form would
/// reject every possible row and leave the table permanently unwritable.
/// </summary>
public class AssetOperationJournalEntryConfiguration : IEntityTypeConfiguration<AssetOperationJournalEntry>
{
    public const string LinkShapeConstraint = "CK_AssetOperationJournalEntries_LinkShape";

    /// <summary>
    /// Admit the produced shape (all four allocation fields null) or the allocation
    /// shape (all four present, amount strictly positive). Every incomplete or mixed
    /// form is rejected by the database, not only by the handler (FR-092, FR-093).
    /// </summary>
    public const string LinkShapeSql =
        "(([LinkPurpose] = 0 " +
        "AND [JournalEntryLineId] IS NULL " +
        "AND [AssetRegistrationLineId] IS NULL " +
        "AND [AllocationRole] IS NULL " +
        "AND [AllocatedBaseAmount] IS NULL) " +
        "OR ([LinkPurpose] = 1 " +
        "AND [JournalEntryLineId] IS NOT NULL " +
        "AND [AssetRegistrationLineId] IS NOT NULL " +
        "AND [AllocationRole] IS NOT NULL " +
        "AND [AllocatedBaseAmount] IS NOT NULL " +
        "AND [AllocatedBaseAmount] > 0))";

    public void Configure(EntityTypeBuilder<AssetOperationJournalEntry> builder)
    {
        builder.ToTable("AssetOperationJournalEntries", t => t.HasCheckConstraint(LinkShapeConstraint, LinkShapeSql));

        builder.HasKey(e => e.Id);

        builder.Property(e => e.LinkPurpose)
            .HasConversion<int>()
            .IsRequired();

        builder.Property(e => e.JournalEntryType)
            .HasConversion<int>()
            .IsRequired();

        builder.Property(e => e.AllocationRole)
            .HasConversion<int>();

        builder.Property(e => e.AllocatedBaseAmount)
            .HasColumnType("decimal(23,2)");

        builder.HasIndex(e => e.AssetOperationId);
        builder.HasIndex(e => e.JournalEntryId);
        builder.HasIndex(e => e.JournalEntryLineId);
        builder.HasIndex(e => e.AssetRegistrationLineId);

        builder.HasOne(e => e.AssetOperation)
            .WithMany()
            .HasForeignKey(e => e.AssetOperationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ERP_Government.Domain.Accounting.Entities.JournalEntry>()
            .WithMany()
            .HasForeignKey(e => e.JournalEntryId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ERP_Government.Domain.Accounting.Entities.JournalEntryLine>()
            .WithMany()
            .HasForeignKey(e => e.JournalEntryLineId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}