using ERP_Government.Domain.Assets.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ERP_Government.Infrastructure.Data.Configurations.Assets;

/// <summary>
/// DEP-043: رأس إضافة التكلفة — المستند كله بلا سطور، ومفتاحه هو معرف العملية.
/// المبلغان (المستند والأساس) <c>decimal(23,2)</c> وسعر الصرف
/// <c>decimal(23,10)</c> مثل بقية مستندات الأصول (research D1).
/// </summary>
public class AssetCostAdditionConfiguration : IEntityTypeConfiguration<AssetCostAddition>
{
    public const string AmountPositiveConstraint = "CK_AssetCostAdditions_AmountPositive";

    public const string AmountPositiveSql = "([Amount] > 0)";

    public void Configure(EntityTypeBuilder<AssetCostAddition> builder)
    {
        builder.ToTable("AssetCostAdditions", t =>
        {
            t.HasCheckConstraint(AmountPositiveConstraint, AmountPositiveSql);
        });

        builder.HasKey(e => e.AssetOperationId);

        builder.Ignore(e => e.Id);

        builder.Property(e => e.Amount)
            .HasColumnType("decimal(23,2)")
            .IsRequired();

        builder.Property(e => e.AmountBase)
            .HasColumnType("decimal(23,2)");

        builder.Property(e => e.ExchangeRate)
            .HasPrecision(23, 10);

        builder.Property(e => e.DocumentNumber)
            .HasMaxLength(100);

        builder.Property(e => e.Notes)
            .HasMaxLength(1000);

        builder.HasOne(e => e.AssetOperation)
            .WithOne()
            .HasForeignKey<AssetCostAddition>(e => e.AssetOperationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.Asset)
            .WithMany()
            .HasForeignKey(e => e.AssetId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.Currency)
            .WithMany()
            .HasForeignKey(e => e.CurrencyId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.CounterAccount)
            .WithMany()
            .HasForeignKey(e => e.CounterAccountId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(e => e.AssetId);
        builder.HasIndex(e => e.CurrencyId);
        builder.HasIndex(e => e.CounterAccountId);
    }
}
