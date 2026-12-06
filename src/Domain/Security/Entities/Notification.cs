using ERP_Government.Domain.Common;
using ERP_Government.Domain.Security.Enums;

namespace ERP_Government.Domain.Security.Entities;

public class Notification : BaseAuditableEntity<long>, IAuditTrailPolicy
{
    bool IAuditTrailPolicy.ShouldAuditInsert => false;

    bool IAuditTrailPolicy.ShouldAuditDelete => false;

    bool IAuditTrailPolicy.IsPropertyExcludedFromAuditTrail(string propertyName) =>
        propertyName is nameof(IsRead) or nameof(ReadAt);

    public int UserId { get; set; }
    public NotificationType NotificationType { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string? DocumentType { get; set; }
    public int? DocumentId { get; set; }
    public NotificationPriority Priority { get; set; }
    public bool IsRead { get; set; }
    public DateTimeOffset? ReadAt { get; set; }

    public User User { get; set; } = null!;
}
