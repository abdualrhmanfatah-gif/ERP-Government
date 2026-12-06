using ERP_Government.Domain.Accounting.Enums;
using ERP_Government.Domain.Common;
using ERP_Government.Domain.FinancialSettings.Entities;
using ERP_Government.Domain.Security.Entities;

namespace ERP_Government.Domain.Accounting.Entities;

public class JournalEntry : BaseAuditableEntity<int>
{
    public string EntryNumber { get; set; } = string.Empty;
    public string? Ref { get; set; }
    public DateOnly DocumentDate { get; set; }
    public DateOnly? PostingDate { get; set; }
    public MoveEntryType? EntryType { get; set; }
    public EntryStatus EntryStatus { get; set; } = EntryStatus.Draft;
    public int? JournalId { get; set; }
    public int PeriodId { get; set; }
    public int FiscalYearId { get; set; }
    public string? Narration { get; set; }
    public int? ReversalOfId { get; set; }
    public string? ReversalReason { get; set; }
    public int? PostedById { get; set; }
    public DateTimeOffset? PostedAt { get; set; }
    public int? CancelledById { get; set; }
    public DateTimeOffset? CancelledAt { get; set; }
    public bool IsSystemGenerated { get; set; }

    // Source identity (D04)
    public string? SourceType { get; set; }
    public int? SourceId { get; set; }
    public int? SourceAttempt { get; set; }
    public string? SourceOperation { get; set; }

    // Posting snapshot — frozen conversion facts (D04)
    public PostingSnapshot? PostingSnapshot { get; set; }

    // Content hash at approval time (T020) — detects tampering before posting
    public string? ApprovedLinesHash { get; set; }

    public byte[] RowVersion { get; set; } = [];

    // Self-referential
    public JournalEntry? ReversalOf { get; set; }

    // Same-module FKs
    public Journal? Journal { get; set; }

    // Cross-module FKs (Module 1)
    public FiscalPeriod? Period { get; set; }
    public FiscalYear? FiscalYear { get; set; }

    // User navigation for audit metadata
    public User? PostedBy { get; set; }
    public User? CancelledBy { get; set; }

    public ICollection<JournalEntryLine> Lines { get; set; } = new List<JournalEntryLine>();
}
