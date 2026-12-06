using ERP_Government.Domain.Common;
using ERP_Government.Domain.Events.Common;

namespace ERP_Government.Domain.Events.Accounting;

public class JournalEntryPosted : BaseEvent, IHasSourceEntity
{
    public int SourceEntityId { get; init; }
    public string SourceEntityType => "JournalEntry";
    public DateTimeOffset OccurredAt { get; init; }
    public long JournalEntryId { get; init; }
    public int? JournalId { get; init; }

    // Source identity (T024)
    public string? SourceType { get; init; }
    public int? SourceId { get; init; }
    public int? SourceAttempt { get; init; }
    public string? SourceOperation { get; init; }
}

public class AssetSourceCompleted : BaseEvent, IHasSourceEntity
{
    public int SourceEntityId { get; init; }
    public string SourceEntityType => "AssetSource";
    public DateTimeOffset OccurredAt { get; init; }
    public string SourceType { get; init; } = string.Empty;
    public int SourceId { get; init; }
    public int SourceAttempt { get; init; }
    public string SourceOperation { get; init; } = string.Empty;
    public long JournalEntryId { get; init; }
}

public class AssetSourceFailed : BaseEvent, IHasSourceEntity
{
    public int SourceEntityId { get; init; }
    public string SourceEntityType => "AssetSource";
    public DateTimeOffset OccurredAt { get; init; }
    public string SourceType { get; init; } = string.Empty;
    public int SourceId { get; init; }
    public int SourceAttempt { get; init; }
    public string SourceOperation { get; init; } = string.Empty;
    public string? FailureReason { get; init; }
}
