using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ERP_Government.Infrastructure.Data.Configurations.Assets;

/// <summary>
/// data-model §10.2. Beyond the precisions and the unique line number, the table
/// carries the amount floor (FR-081) and one input-matrix constraint per method
/// family, so a row can only hold the inputs of the method it names (FR-078).
/// </summary>
public class AssetDepreciationLineConfiguration : IEntityTypeConfiguration<AssetDepreciationLine>
{
    public const string AmountNonNegativeConstraint = "CK_AssetDepreciationLines_AmountNonNegative";
    public const string TimeInputsConstraint = "CK_AssetDepreciationLines_TimeInputs";
    public const string RateInputsConstraint = "CK_AssetDepreciationLines_RateInputs";
    public const string UnitInputsConstraint = "CK_AssetDepreciationLines_UnitInputs";

    public const string TimeInputsSql =
        "([Method] = 0 " +
        "AND [RemainingLifeMonths] IS NOT NULL " +
        "AND [DepreciationRate] IS NULL " +
        "AND [UnitsUsed] IS NULL " +
        "AND [RemainingUnitsBefore] IS NULL)";

    public const string RateInputsSql =
        "([Method] = 1 " +
        "AND [DepreciationRate] IS NOT NULL " +
        "AND [RemainingLifeMonths] IS NULL " +
        "AND [UnitsUsed] IS NULL " +
        "AND [RemainingUnitsBefore] IS NULL)";

    public const string UnitInputsSql =
        "([Method] = 2 " +
        "AND [UnitsUsed] IS NOT NULL " +
        "AND [RemainingUnitsBefore] IS NOT NULL " +
        "AND [RemainingLifeMonths] IS NULL " +
        "AND [DepreciationRate] IS NULL)";

    public void Configure(EntityTypeBuilder<AssetDepreciationLine> builder)
    {
        builder.ToTable("AssetDepreciationLines", t =>
        {
            t.HasCheckConstraint(AmountNonNegativeConstraint, "([Amount] >= 0)");
            t.HasCheckConstraint(TimeInputsConstraint, TimeInputsSql);
            t.HasCheckConstraint(RateInputsConstraint, RateInputsSql);
            t.HasCheckConstraint(UnitInputsConstraint, UnitInputsSql);
        });

        builder.HasKey(e => e.Id);

        builder.Property(e => e.Method)
            .HasConversion<int>()
            .IsRequired();

        builder.Property(e => e.ProrationConvention)
            .HasConversion<int>()
            .IsRequired();

        builder.Property(e => e.CarryingAmountBefore)
            .HasColumnType("decimal(23,2)");

        builder.Property(e => e.AccumulatedDepreciationBefore)
            .HasColumnType("decimal(23,2)");

        builder.Property(e => e.ResidualValue)
            .HasColumnType("decimal(23,2)");

        builder.Property(e => e.RemainingLifeMonths)
            .HasColumnType("decimal(18,6)");

        builder.Property(e => e.DepreciationRate)
            .HasColumnType("decimal(18,10)");

        builder.Property(e => e.UnitsUsed)
            .HasColumnType("decimal(19,4)");

        builder.Property(e => e.RemainingUnitsBefore)
            .HasColumnType("decimal(19,4)");

        builder.Property(e => e.Amount)
            .HasColumnType("decimal(23,2)");

        builder.Property(e => e.Notes)
            .HasMaxLength(2000);

        builder.Property(e => e.RowVersion)
            .IsRowVersion();

        builder.HasIndex(e => new { e.AssetOperationId, e.LineNumber })
            .IsUnique();

        builder.HasIndex(e => e.AssetOperationId);
        builder.HasIndex(e => e.AssetId);

        builder.HasOne(e => e.AssetDepreciationRun)
            .WithMany()
            .HasForeignKey(e => e.AssetOperationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.Asset)
            .WithMany()
            .HasForeignKey(e => e.AssetId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
