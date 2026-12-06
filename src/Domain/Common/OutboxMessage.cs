namespace ERP_Government.Domain.Common;

public class OutboxMessage : BaseEntity<int>
{
    public string TypeName { get; init; } = string.Empty;
    public string Payload { get; init; } = string.Empty;
    public string? AggregateId { get; init; }
    public Guid CorrelationId { get; init; } = Guid.NewGuid();
    public OutboxMessageStatus Status { get; set; } = OutboxMessageStatus.Pending;
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ProcessedAt { get; set; }
    public int RetryCount { get; set; }
    public DateTimeOffset? NextRetryAt { get; set; }
    public string? ErrorMessage { get; set; }
    public DateTimeOffset? LeaseExpiry { get; set; }

    /// <summary>
    /// When the most recent delivery attempt was claimed. Distinct from
    /// <see cref="NextRetryAt"/> (the <em>next</em> scheduled attempt, nulled on
    /// terminal failure) and from <see cref="LeaseExpiry"/> (a lease deadline,
    /// cleared on both success and failure). Without it a processing indicator has
    /// no honest attempt time to show — see DEP-034, research D15.
    /// </summary>
    public DateTimeOffset? LastAttemptAt { get; set; }
}
