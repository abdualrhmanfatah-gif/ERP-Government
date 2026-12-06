using System.Globalization;
using System.Runtime.CompilerServices;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Domain.Common;
using ERP_Government.Domain.Security.Entities;
using ERP_Government.Domain.Security.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace ERP_Government.Infrastructure.Data.Interceptors;

public class AuditableEntityInterceptor : SaveChangesInterceptor
{
    private const int MaxDocumentKeyLength = 128;

    private readonly IUser _user;
    private readonly TimeProvider _dateTime;
    private readonly IRequestContext _requestContext;
    private readonly ConditionalWeakTable<DbContext, List<PendingAuditInsert>> _pendingInserts = new();

    public AuditableEntityInterceptor(
        IUser user,
        TimeProvider dateTime,
        IRequestContext requestContext)
    {
        _user = user;
        _dateTime = dateTime;
        _requestContext = requestContext;
    }

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        UpdateEntities(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        UpdateEntities(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        PersistPendingInsertAuditTrails(eventData.Context);
        return base.SavedChanges(eventData, result);
    }

    public override async ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData,
        int result,
        CancellationToken cancellationToken = default)
    {
        await PersistPendingInsertAuditTrailsAsync(eventData.Context, cancellationToken);
        return await base.SavedChangesAsync(eventData, result, cancellationToken);
    }

    public override void SaveChangesFailed(DbContextErrorEventData eventData)
    {
        if (eventData.Context is not null)
        {
            _pendingInserts.Remove(eventData.Context);
        }

        base.SaveChangesFailed(eventData);
    }

    public override Task SaveChangesFailedAsync(
        DbContextErrorEventData eventData,
        CancellationToken cancellationToken = default)
    {
        if (eventData.Context is not null)
        {
            _pendingInserts.Remove(eventData.Context);
        }

        return base.SaveChangesFailedAsync(eventData, cancellationToken);
    }

    public void UpdateEntities(DbContext? context)
    {
        if (context is null) return;

        // Clear any leftover pending inserts before starting a fresh SaveChanges pass
        _pendingInserts.Remove(context);

        var utcNow = _dateTime.GetUtcNow();

        // Collect entries first to avoid "collection was modified" during enumeration
        var entries = context.ChangeTracker.Entries<IAuditableEntity>().ToList();

        foreach (var entry in entries)
        {
            // Skip immutable entities — handled by ImmutableEntityConstraint
            if (!ShouldAudit(entry)) continue;

            // Stamp temporal audit fields
            if (entry.State is EntityState.Added or EntityState.Modified || entry.HasChangedOwnedEntities())
            {
                if (entry.State == EntityState.Added)
                {
                    entry.Entity.CreatedBy = GetUserId();
                    entry.Entity.Created = utcNow;
                }
                entry.Entity.LastModifiedBy = GetUserId();
                entry.Entity.LastModified = utcNow;
            }

            // Capture change-tracking audit record respecting entity audit policy
            CaptureAuditRecord(context, entry, utcNow);
        }
    }

    private void CaptureAuditRecord(DbContext context, EntityEntry<IAuditableEntity> entry, DateTimeOffset utcNow)
    {
        var policy = entry.Entity as IAuditTrailPolicy;

        switch (entry.State)
        {
            case EntityState.Added:
                if (policy is { ShouldAuditInsert: false }) return;
                CaptureInsert(context, entry, utcNow, policy);
                break;
            case EntityState.Modified:
                if (policy is { ShouldAuditUpdate: false }) return;
                CaptureUpdate(context, entry, utcNow, policy);
                break;
            case EntityState.Deleted:
                if (policy is { ShouldAuditDelete: false }) return;
                CaptureDelete(context, entry, utcNow, policy);
                break;
        }
    }

    private void CaptureInsert(
        DbContext context,
        EntityEntry<IAuditableEntity> entry,
        DateTimeOffset utcNow,
        IAuditTrailPolicy? policy)
    {
        var userId = GetUserIdAsInt();

        // Skip audit trail when no valid user context (e.g. during seeding)
        if (userId is null) return;

        // Defer inserts with database-generated temporary keys until SavedChanges
        // so AuditTrail captures the final SQL Server IDENTITY value without updating an IImmutableEntity.
        if (HasTemporaryPrimaryKey(entry))
        {
            var pending = _pendingInserts.GetOrCreateValue(context);
            pending.Add(new PendingAuditInsert(entry, utcNow, userId.Value, _requestContext.IpAddress, policy));
            return;
        }

        AddInsertAuditTrail(context, entry, utcNow, userId.Value, _requestContext.IpAddress, policy);
    }

    private void PersistPendingInsertAuditTrails(DbContext? context)
    {
        if (context is null) return;
        if (!_pendingInserts.TryGetValue(context, out var pending) || pending.Count == 0) return;

        _pendingInserts.Remove(context);

        foreach (var item in pending)
        {
            AddInsertAuditTrail(context, item.Entry, item.UtcNow, item.UserId, item.IpAddress, item.Policy);
        }

        context.SaveChanges();
    }

    private async Task PersistPendingInsertAuditTrailsAsync(DbContext? context, CancellationToken cancellationToken)
    {
        if (context is null) return;
        if (!_pendingInserts.TryGetValue(context, out var pending) || pending.Count == 0) return;

        _pendingInserts.Remove(context);

        foreach (var item in pending)
        {
            AddInsertAuditTrail(context, item.Entry, item.UtcNow, item.UserId, item.IpAddress, item.Policy);
        }

        await context.SaveChangesAsync(cancellationToken);
    }

    private static void AddInsertAuditTrail(
        DbContext context,
        EntityEntry<IAuditableEntity> entry,
        DateTimeOffset utcNow,
        int userId,
        string? ipAddress,
        IAuditTrailPolicy? policy)
    {
        var (documentId, documentKey) = GetDocumentIdentity(entry);
        var newValues = AuditTrailChangeTracker.CaptureValues(entry, policy);

        context.Set<AuditTrail>().Add(new AuditTrail
        {
            EventCategory = "EntityChange",
            DocumentType = entry.Entity.GetType().Name,
            DocumentId = documentId,
            DocumentKey = documentKey,
            Action = AuditAction.Create,
            UserId = userId,
            Success = true,
            Timestamp = utcNow,
            NewValues = newValues,
            IpAddress = ipAddress
        });
    }

    private void CaptureUpdate(
        DbContext context,
        EntityEntry<IAuditableEntity> entry,
        DateTimeOffset utcNow,
        IAuditTrailPolicy? policy)
    {
        var changes = AuditTrailChangeTracker.CaptureChanges(entry, policy);

        // No-op optimization: skip if no actual auditable property changes
        if (changes is null) return;

        var userId = GetUserIdAsInt();
        if (userId is null) return;

        var (documentId, documentKey) = GetDocumentIdentity(entry);
        var (oldValues, newValues, fieldChanges, changeSummary) = changes.Value;

        context.Set<AuditTrail>().Add(new AuditTrail
        {
            EventCategory = "EntityChange",
            DocumentType = entry.Entity.GetType().Name,
            DocumentId = documentId,
            DocumentKey = documentKey,
            Action = AuditAction.Update,
            UserId = userId,
            Success = true,
            Timestamp = utcNow,
            OldValues = oldValues,
            NewValues = newValues,
            FieldChanges = fieldChanges,
            ChangeSummary = changeSummary,
            IpAddress = _requestContext.IpAddress
        });
    }

    private void CaptureDelete(
        DbContext context,
        EntityEntry<IAuditableEntity> entry,
        DateTimeOffset utcNow,
        IAuditTrailPolicy? policy)
    {
        var userId = GetUserIdAsInt();
        if (userId is null) return;

        var (documentId, documentKey) = GetDocumentIdentity(entry);
        var oldValues = AuditTrailChangeTracker.CaptureValues(entry, policy);

        context.Set<AuditTrail>().Add(new AuditTrail
        {
            EventCategory = "EntityChange",
            DocumentType = entry.Entity.GetType().Name,
            DocumentId = documentId,
            DocumentKey = documentKey,
            Action = AuditAction.Delete,
            UserId = userId,
            Success = true,
            Timestamp = utcNow,
            OldValues = oldValues,
            IpAddress = _requestContext.IpAddress
        });
    }

    private static bool ShouldAudit(EntityEntry entry)
    {
        // Skip IImmutableEntity implementations (AuditTrail, SecurityAuditLog)
        // These are INSERT-only, handled by ImmutableEntityConstraint for protection
        if (typeof(IImmutableEntity).IsAssignableFrom(entry.Entity.GetType())) return false;

        return true;
    }

    private static bool HasTemporaryPrimaryKey(EntityEntry entry)
    {
        var keyProperties = entry.Metadata.FindPrimaryKey()?.Properties;
        if (keyProperties is null || keyProperties.Count == 0) return false;

        foreach (var kp in keyProperties)
        {
            if (entry.Property(kp.Name).IsTemporary)
            {
                return true;
            }
        }

        return false;
    }

    private static (long? DocumentId, string DocumentKey) GetDocumentIdentity(EntityEntry entry)
    {
        var keyProperties = entry.Metadata.FindPrimaryKey()?.Properties;
        if (keyProperties is null || keyProperties.Count == 0)
        {
            throw new InvalidOperationException(
                $"Entity '{entry.Entity.GetType().Name}' has no primary key configured for audit trail tracking.");
        }

        if (keyProperties.Count == 1)
        {
            var prop = entry.Property(keyProperties[0].Name);
            var rawValue = prop.CurrentValue ?? prop.OriginalValue;

            if (rawValue is null || prop.IsTemporary)
            {
                throw new InvalidOperationException(
                    $"Cannot capture AuditTrail identity for '{entry.Entity.GetType().Name}': primary key '{keyProperties[0].Name}' is missing or temporary.");
            }

            return rawValue switch
            {
                int intVal => (intVal, intVal.ToString(CultureInfo.InvariantCulture)),
                long longVal => (longVal, longVal.ToString(CultureInfo.InvariantCulture)),
                short shortVal => (shortVal, shortVal.ToString(CultureInfo.InvariantCulture)),
                byte byteVal => (byteVal, byteVal.ToString(CultureInfo.InvariantCulture)),
                uint uintVal => (uintVal, uintVal.ToString(CultureInfo.InvariantCulture)),
                _ => (null, EnsureValidDocumentKey(entry.Entity.GetType().Name, FormatKeyPart(rawValue)))
            };
        }

        var parts = new List<string>(keyProperties.Count);
        foreach (var kp in keyProperties)
        {
            var prop = entry.Property(kp.Name);
            var rawValue = prop.CurrentValue ?? prop.OriginalValue;

            if (rawValue is null || prop.IsTemporary)
            {
                throw new InvalidOperationException(
                    $"Cannot capture composite AuditTrail identity for '{entry.Entity.GetType().Name}': key part '{kp.Name}' is missing or temporary.");
            }

            parts.Add($"{kp.Name}={FormatKeyPart(rawValue)}");
        }

        var compositeKey = EnsureValidDocumentKey(entry.Entity.GetType().Name, string.Join(";", parts));
        return (null, compositeKey);
    }

    private static string FormatKeyPart(object value) => value switch
    {
        string str => Uri.EscapeDataString(str),
        DateTime dt => dt.ToString("O", CultureInfo.InvariantCulture),
        DateTimeOffset dto => dto.ToString("O", CultureInfo.InvariantCulture),
        DateOnly d => d.ToString("O", CultureInfo.InvariantCulture),
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => Uri.EscapeDataString(value.ToString() ?? string.Empty)
    };

    private static string EnsureValidDocumentKey(string entityName, string key)
    {
        if (key.Length > MaxDocumentKeyLength)
        {
            throw new InvalidOperationException(
                $"AuditTrail DocumentKey for '{entityName}' exceeds maximum length of {MaxDocumentKeyLength} characters.");
        }

        return key;
    }

    private string GetUserId() => _user.Id?.ToString() ?? string.Empty;

    private int? GetUserIdAsInt() => _user.Id;

    private sealed record PendingAuditInsert(
        EntityEntry<IAuditableEntity> Entry,
        DateTimeOffset UtcNow,
        int UserId,
        string? IpAddress,
        IAuditTrailPolicy? Policy);
}

public static class Extensions
{
    public static bool HasChangedOwnedEntities(this EntityEntry entry) =>
        entry.References.Any(r =>
            r.TargetEntry != null &&
            r.TargetEntry.Metadata.IsOwned() &&
            (r.TargetEntry.State == EntityState.Added || r.TargetEntry.State == EntityState.Modified));
}
