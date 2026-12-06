using ERP_Government.Domain.Accounting.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ERP_Government.Infrastructure.Data.Configurations.Accounting;

public class JournalEntryConfiguration : IEntityTypeConfiguration<JournalEntry>
{
    public void Configure(EntityTypeBuilder<JournalEntry> builder)
    {
        builder.ToTable("JournalEntries");

        builder.HasKey(e => e.Id);

        builder.Property(e => e.EntryNumber)
            .HasMaxLength(50)
            .IsRequired();

        builder.Property(e => e.Ref)
            .HasMaxLength(200);

        builder.Property(e => e.EntryType)
            .HasMaxLength(20);

        builder.Property(e => e.EntryStatus)
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsRequired();

        builder.Property(e => e.Narration)
            .HasMaxLength(1000);

        builder.Property(e => e.ReversalReason)
            .HasMaxLength(500);

        builder.Property(e => e.SourceType)
            .HasMaxLength(50);

        builder.Property(e => e.SourceOperation)
            .HasMaxLength(50);

        builder.Property(e => e.ApprovedLinesHash)
            .HasMaxLength(100);

        builder.Property(e => e.RowVersion)
            .IsRowVersion();

        builder.OwnsOne(e => e.PostingSnapshot, ps =>
        {
            ps.ToJson();
            ps.Property(p => p.SchemaVersion);
            ps.Property(p => p.BaseCurrencyId);
            ps.Property(p => p.EffectiveDate);
            ps.OwnsMany(p => p.Lines, line =>
            {
                line.Property(l => l.JournalEntryLineId);
                line.Property(l => l.CurrencyId);
                line.Property(l => l.OriginalAmount).HasColumnType("decimal(23,2)");
                line.Property(l => l.BaseCurrencyId);
                line.Property(l => l.ExchangeRate).HasPrecision(18, 6);
                line.Property(l => l.ExchangeRateDate);
                line.Property(l => l.BaseAmount).HasColumnType("decimal(23,2)");
            });
        });

        builder.HasIndex(e => e.EntryNumber)
            .IsUnique();

        builder.HasIndex(e => e.JournalId);

        builder.HasIndex(e => e.PeriodId);

        builder.HasIndex(e => e.FiscalYearId);


        builder.HasIndex(e => e.ReversalOfId);

        builder.HasIndex(e => e.PostedById);

        builder.HasIndex(e => e.CancelledById);

        // Performance indexes for reports
        builder.HasIndex(e => new { e.EntryStatus, e.DocumentDate })
            .HasDatabaseName("IX_JournalEntries_EntryStatus_DocumentDate");

        // Self-referential FK
        builder.HasOne(e => e.ReversalOf)
            .WithMany()
            .HasForeignKey(e => e.ReversalOfId)
            .OnDelete(DeleteBehavior.Restrict);

        // Source identity unique index (D04) - prevents duplicate journal entries for same source
        builder.HasIndex(e => new { e.SourceType, e.SourceId, e.SourceAttempt, e.SourceOperation })
            .IsUnique()
            .HasFilter("[SourceType] IS NOT NULL AND [SourceId] IS NOT NULL AND [SourceAttempt] IS NOT NULL AND [SourceOperation] IS NOT NULL");

        // Same-module FK
        builder.HasOne(e => e.Journal)
            .WithMany()
            .HasForeignKey(e => e.JournalId)
            .OnDelete(DeleteBehavior.Restrict);

        // Cross-module FKs (Module 1)
        builder.HasOne(e => e.Period)
            .WithMany()
            .HasForeignKey(e => e.PeriodId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.FiscalYear)
            .WithMany()
            .HasForeignKey(e => e.FiscalYearId)
            .OnDelete(DeleteBehavior.Restrict);

        // User navigation FKs for audit metadata
        builder.HasOne(e => e.PostedBy)
            .WithMany()
            .HasForeignKey(e => e.PostedById)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.CancelledBy)
            .WithMany()
            .HasForeignKey(e => e.CancelledById)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Ignore(e => e.DomainEvents);
    }
}
