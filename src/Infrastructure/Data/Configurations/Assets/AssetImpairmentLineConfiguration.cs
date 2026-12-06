using ERP_Government.Domain.Assets.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ERP_Government.Infrastructure.Data.Configurations.Assets;

/// <summary>
/// data-model §9.2. Beyond money at decimal(23,2) and the unique line number,
/// both mandated check constraints: the carrying amount never goes negative,
/// and the recovery ceiling bounds the carrying value <b>after</b> the recovery —
/// not the recovery amount (FR-073, FR-075, research D22). The ceiling column
/// stays nullable because a recognition line legitimately has none; requiring it
/// on a recovery is the handler's rule (FR-075).
/// </summary>
public class AssetImpairmentLineConfiguration : IEntityTypeConfiguration<AssetImpairmentLine>
{
    public const string CarryingNonNegativeConstraint =
        "CK_AssetImpairmentLines_CarryingNonNegative";

    public const string RecoveryCeilingConstraint =
        "CK_AssetImpairmentLines_RecoveryCeiling";

    public const string CarryingNonNegativeSql =
        "([CarryingAmountAfter] >= 0)";

    public const string RecoveryCeilingSql =
        "([RecoveryCeiling] IS NULL OR [CarryingAmountAfter] <= [RecoveryCeiling])";

    public void Configure(EntityTypeBuilder<AssetImpairmentLine> builder)
    {
        builder.ToTable("AssetImpairmentLines", t =>
        {
            t.HasCheckConstraint(CarryingNonNegativeConstraint, CarryingNonNegativeSql);
            t.HasCheckConstraint(RecoveryCeilingConstraint, RecoveryCeilingSql);
        });

        builder.HasKey(e => e.Id);

        builder.Property(e => e.CarryingAmountBefore)
            .HasColumnType("decimal(23,2)");

        builder.Property(e => e.AccumulatedImpairmentBefore)
            .HasColumnType("decimal(23,2)");

        builder.Property(e => e.RecoverableAmount)
            .HasColumnType("decimal(23,2)");

        builder.Property(e => e.Amount)
            .HasColumnType("decimal(23,2)");

        builder.Property(e => e.CarryingAmountAfter)
            .HasColumnType("decimal(23,2)");

        builder.Property(e => e.RecoveryCeiling)
            .HasColumnType("decimal(23,2)");

        builder.Property(e => e.ReserveImpact)
            .HasColumnType("decimal(23,2)");

        builder.Property(e => e.SurplusDeficitImpact)
            .HasColumnType("decimal(23,2)");

        builder.Property(e => e.Reason)
            .HasMaxLength(1000)
            .IsRequired();

        builder.Property(e => e.Notes)
            .HasMaxLength(2000);

        builder.Property(e => e.RowVersion)
            .IsRowVersion();

        builder.HasIndex(e => new { e.AssetOperationId, e.LineNumber })
            .IsUnique();

        builder.HasIndex(e => e.AssetOperationId);
        builder.HasIndex(e => e.AssetId);

        builder.HasOne(e => e.AssetImpairment)
            .WithMany(x => x.Lines)
            .HasForeignKey(e => e.AssetOperationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.Asset)
            .WithMany()
            .HasForeignKey(e => e.AssetId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
