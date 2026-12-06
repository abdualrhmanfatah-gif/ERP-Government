using ERP_Government.Domain.Assets.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ERP_Government.Infrastructure.Data.Configurations.Assets;

/// <summary>
/// data-model §8.2. Money at decimal(23,2), the unique line number with the
/// operation, and the identity check constraint: the stored difference is
/// always <c>NewBookValue − OldBookValue</c> (FR-067).
/// </summary>
public class AssetRevaluationLineConfiguration : IEntityTypeConfiguration<AssetRevaluationLine>
{
    public const string RevaluationConstraint = "CK_AssetRevaluationLines_Revaluation";

    public const string RevaluationSql =
        "([RevaluationAmount] = [NewBookValue] - [OldBookValue])";

    public void Configure(EntityTypeBuilder<AssetRevaluationLine> builder)
    {
        builder.ToTable("AssetRevaluationLines", t =>
        {
            t.HasCheckConstraint(RevaluationConstraint, RevaluationSql);
        });

        builder.HasKey(e => e.Id);

        builder.Property(e => e.OldGrossAmount)
            .HasColumnType("decimal(23,2)");

        builder.Property(e => e.OldAccumulatedDepreciation)
            .HasColumnType("decimal(23,2)");

        builder.Property(e => e.OldAccumulatedImpairment)
            .HasColumnType("decimal(23,2)");

        builder.Property(e => e.OldBookValue)
            .HasColumnType("decimal(23,2)");

        builder.Property(e => e.NewGrossAmount)
            .HasColumnType("decimal(23,2)");

        builder.Property(e => e.NewAccumulatedDepreciation)
            .HasColumnType("decimal(23,2)");

        builder.Property(e => e.NewAccumulatedImpairment)
            .HasColumnType("decimal(23,2)");

        builder.Property(e => e.NewBookValue)
            .HasColumnType("decimal(23,2)");

        builder.Property(e => e.RevaluationAmount)
            .HasColumnType("decimal(23,2)");

        builder.Property(e => e.ReserveImpact)
            .HasColumnType("decimal(23,2)");

        builder.Property(e => e.SurplusDeficitImpact)
            .HasColumnType("decimal(23,2)");

        builder.Property(e => e.Notes)
            .HasMaxLength(2000);

        builder.Property(e => e.RowVersion)
            .IsRowVersion();

        builder.HasIndex(e => new { e.AssetOperationId, e.LineNumber })
            .IsUnique();

        builder.HasIndex(e => e.AssetOperationId);
        builder.HasIndex(e => e.AssetId);

        builder.HasOne(e => e.AssetRevaluation)
            .WithMany(x => x.Lines)
            .HasForeignKey(e => e.AssetOperationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.Asset)
            .WithMany()
            .HasForeignKey(e => e.AssetId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
