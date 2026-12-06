using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Domain.FinancialSettings.Entities;
using ERP_Government.Domain.Security.Entities;
using ERP_Government.Domain.Security.Enums;
using ERP_Government.Infrastructure.Data;
using ERP_Government.Infrastructure.Data.Interceptors;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Moq;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Interceptors;

[TestFixture]
public class AuditableEntityInterceptorTests
{
    private DbContextOptions<ApplicationDbContext> _options = null!;
    private Mock<IUser> _userMock = null!;
    private Mock<TimeProvider> _timeProviderMock = null!;
    private Mock<IRequestContext> _requestContextMock = null!;
    private DateTimeOffset _fixedTime;

    [SetUp]
    public void SetUp()
    {
        _fixedTime = new DateTimeOffset(2026, 8, 24, 12, 0, 0, TimeSpan.Zero);

        _userMock = new Mock<IUser>();
        _userMock.Setup(u => u.Id).Returns(42);

        _timeProviderMock = new Mock<TimeProvider>();
        _timeProviderMock.Setup(t => t.GetUtcNow()).Returns(_fixedTime);

        _requestContextMock = new Mock<IRequestContext>();
        _requestContextMock.Setup(r => r.IpAddress).Returns("127.0.0.1");
        _requestContextMock.Setup(r => r.Endpoint).Returns("/api/test");

        _options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .AddInterceptors(
                new ImmutableEntityConstraint(),
                new AuditableEntityInterceptor(
                    _userMock.Object,
                    _timeProviderMock.Object,
                    _requestContextMock.Object))
            .Options;
    }

    private ApplicationDbContext CreateContext() => new(_options);

    [Test]
    public async Task SaveChanges_Insert_CreatesAuditTrailWithCreatedAction()
    {
        using var context = CreateContext();

        var currency = new Currency
        {
            Code = "USD",
            Name = "US Dollar",
            Symbol = "$",
            DecimalPlaces = 2,
            RoundingPrecision = 0.01m,
            IsActive = true
        };

        context.Currencies.Add(currency);
        await context.SaveChangesAsync();

        var auditTrail = context.AuditTrails
            .FirstOrDefault(a => a.DocumentType == "Currency" && a.Action == AuditAction.Create);

        auditTrail.ShouldNotBeNull();
        auditTrail.DocumentId.ShouldBe(currency.Id);
        auditTrail.NewValues.ShouldNotBeNull();
        auditTrail.NewValues.ShouldContain("USD");
        auditTrail.NewValues.ShouldContain("US Dollar");
        auditTrail.OldValues.ShouldBeNull();
        auditTrail.ChangeSummary.ShouldBeNull();
        auditTrail.UserId.ShouldBe(42);
        auditTrail.Timestamp.ShouldBe(_fixedTime);
        auditTrail.Success.ShouldBeTrue();
        auditTrail.EventCategory.ShouldBe("EntityChange");
        auditTrail.IpAddress.ShouldBe("127.0.0.1");
    }

    [Test]
    public async Task SaveChanges_Update_WhenPropertiesChanged_CreatesAuditTrailWithUpdatedAction()
    {
        using var context = CreateContext();

        var currency = new Currency
        {
            Code = "USD",
            Name = "USD",
            Symbol = "$",
            DecimalPlaces = 2,
            RoundingPrecision = 0.01m,
            IsActive = true
        };
        context.Currencies.Add(currency);
        await context.SaveChangesAsync();

        // Clear change tracker to simulate fresh request
        context.ChangeTracker.Clear();

        // Reload and modify
        var loaded = await context.Currencies.FindAsync(currency.Id);
        loaded.ShouldNotBeNull();
        loaded.Name = "US Dollar";

        await context.SaveChangesAsync();

        var auditTrail = context.AuditTrails
            .FirstOrDefault(a => a.DocumentType == "Currency" && a.Action == AuditAction.Update);

        auditTrail.ShouldNotBeNull();
        auditTrail.OldValues.ShouldNotBeNull();
        auditTrail.OldValues.ShouldContain("USD");
        auditTrail.NewValues.ShouldNotBeNull();
        auditTrail.NewValues.ShouldContain("US Dollar");
        auditTrail.FieldChanges.ShouldNotBeNull();
        auditTrail.FieldChanges.ShouldContain("Name");
        auditTrail.ChangeSummary.ShouldNotBeNull();
        auditTrail.ChangeSummary.ShouldContain("Name");
        auditTrail.ChangeSummary.ShouldContain("USD");
        auditTrail.ChangeSummary.ShouldContain("US Dollar");
    }

    [Test]
    public async Task SaveChanges_Delete_CreatesAuditTrailWithDeletedAction()
    {
        using var context = CreateContext();

        var currency = new Currency
        {
            Code = "USD",
            Name = "US Dollar",
            Symbol = "$",
            DecimalPlaces = 2,
            RoundingPrecision = 0.01m,
            IsActive = true
        };
        context.Currencies.Add(currency);
        await context.SaveChangesAsync();

        context.ChangeTracker.Clear();

        var loaded = await context.Currencies.FindAsync(currency.Id);
        loaded.ShouldNotBeNull();
        context.Currencies.Remove(loaded);

        await context.SaveChangesAsync();

        var auditTrail = context.AuditTrails
            .FirstOrDefault(a => a.DocumentType == "Currency" && a.Action == AuditAction.Delete);

        auditTrail.ShouldNotBeNull();
        auditTrail.OldValues.ShouldNotBeNull();
        auditTrail.OldValues.ShouldContain("USD");
        auditTrail.NewValues.ShouldBeNull();
    }

    [Test]
    public async Task SaveChanges_Update_NoOp_DoesNotCreateAuditTrail()
    {
        using var context = CreateContext();

        var currency = new Currency
        {
            Code = "USD",
            Name = "US Dollar",
            Symbol = "$",
            DecimalPlaces = 2,
            RoundingPrecision = 0.01m,
            IsActive = true
        };
        context.Currencies.Add(currency);
        await context.SaveChangesAsync();
        var countAfterInsert = await context.AuditTrails.CountAsync();

        context.ChangeTracker.Clear();

        // Reload without changing anything
        var loaded = await context.Currencies.FindAsync(currency.Id);
        loaded.ShouldNotBeNull();
        // No property changes — touch LastModified to trigger Modified state
        // but the interceptor should detect no actual property changes

        await context.SaveChangesAsync();
        var countAfterNoOp = await context.AuditTrails.CountAsync();

        // Should only have the insert audit record, no update record
        countAfterNoOp.ShouldBe(countAfterInsert);
    }

    [Test]
    public async Task SaveChanges_MultipleEntities_CreatesAuditTrailForEach()
    {
        using var context = CreateContext();

        var currency = new Currency
        {
            Code = "USD",
            Name = "US Dollar",
            Symbol = "$",
            DecimalPlaces = 2,
            RoundingPrecision = 0.01m,
            IsActive = true
        };

        var currency2 = new Currency
        {
            Code = "EUR",
            Name = "Euro",
            Symbol = "€",
            DecimalPlaces = 2,
            RoundingPrecision = 0.01m,
            IsActive = true
        };

        context.Currencies.AddRange(currency, currency2);
        await context.SaveChangesAsync();

        var auditTrails = context.AuditTrails
            .Where(a => a.DocumentType == "Currency")
            .ToList();

        auditTrails.Count.ShouldBe(2);
        auditTrails.ShouldAllBe(a => a.Action == AuditAction.Create);
    }

    [Test]
    public async Task SaveChanges_SoftDelete_CreatesAuditTrailWithUpdatedAction()
    {
        using var context = CreateContext();

        var currency = new Currency
        {
            Code = "USD",
            Name = "US Dollar",
            Symbol = "$",
            DecimalPlaces = 2,
            RoundingPrecision = 0.01m,
            IsActive = true
        };
        context.Currencies.Add(currency);
        await context.SaveChangesAsync();

        context.ChangeTracker.Clear();

        var loaded = await context.Currencies.FindAsync(currency.Id);
        loaded.ShouldNotBeNull();
        loaded.IsActive = false;

        await context.SaveChangesAsync();

        var auditTrail = context.AuditTrails
            .FirstOrDefault(a => a.DocumentType == "Currency" && a.Action == AuditAction.Update);

        auditTrail.ShouldNotBeNull();
        auditTrail.ChangeSummary.ShouldNotBeNull();
        auditTrail.ChangeSummary.ShouldContain("IsActive");
    }

    [Test]
    public void SaveChanges_ImmutableEntity_ThrowsInvalidOperationException()
    {
        using var context = CreateContext();

        // Manually add an AuditTrail record (bypass interceptor for INSERT)
        context.AuditTrails.Add(new AuditTrail
        {
            EventCategory = "Test",
            Action = AuditAction.Create,
            UserId = 1,
            Timestamp = _fixedTime,
            Success = true
        });
        context.SaveChanges();

        context.ChangeTracker.Clear();

        var record = context.AuditTrails.First();
        record.EventCategory = "Tampered";

        var ex = Should.Throw<InvalidOperationException>(() => context.SaveChanges());
        ex.Message.ShouldContain("IImmutableEntity");
    }

    [Test]
    public void SaveChanges_DeleteImmutableEntity_ThrowsInvalidOperationException()
    {
        using var context = CreateContext();

        context.AuditTrails.Add(new AuditTrail
        {
            EventCategory = "Test",
            Action = AuditAction.Create,
            UserId = 1,
            Timestamp = _fixedTime,
            Success = true
        });
        context.SaveChanges();

        context.ChangeTracker.Clear();

        var record = context.AuditTrails.First();
        context.AuditTrails.Remove(record);

        var ex = Should.Throw<InvalidOperationException>(() => context.SaveChanges());
        ex.Message.ShouldContain("IImmutableEntity");
    }

    [Test]
    public async Task SaveChanges_SecurityAuditLog_Immutable()
    {
        using var context = CreateContext();

        // Add SecurityAuditLog directly (bypass interceptor)
        context.SecurityAuditLogs.Add(new SecurityAuditLog
        {
            EventCategory = "Security",
            Action = "Login",
            UserId = 1,
            Timestamp = _fixedTime,
            Success = true
        });
        await context.SaveChangesAsync();

        context.ChangeTracker.Clear();

        var record = await context.SecurityAuditLogs.FirstAsync();
        record.EntityName = "Tampered";

        var ex = Should.Throw<InvalidOperationException>(() => context.SaveChanges());
        ex.Message.ShouldContain("IImmutableEntity");
    }

    [Test]
    public async Task SaveChanges_Insert_Allowed_On_ImmutableEntity()
    {
        using var context = CreateContext();

        // INSERT should be allowed for IImmutableEntity
        context.AuditTrails.Add(new AuditTrail
        {
            EventCategory = "Test",
            Action = AuditAction.Create,
            UserId = 1,
            Timestamp = _fixedTime,
            Success = true
        });

        // Should not throw
        await context.SaveChangesAsync();

        context.AuditTrails.Count().ShouldBe(1);
    }

    [Test]
    public async Task SaveChanges_Insert_WhenPropertiesExceed16KB_TruncatesJson()
    {
        using var context = CreateContext();

        // Create a currency with a very long name (>16KB when serialized)
        var longName = new string('X', 20000); // 20KB > 16KB limit
        var currency = new Currency
        {
            Code = "TST",
            Name = longName,
            Symbol = "T",
            DecimalPlaces = 2,
            RoundingPrecision = 0.01m,
            IsActive = true
        };

        context.Currencies.Add(currency);
        await context.SaveChangesAsync();

        var auditTrail = context.AuditTrails
            .FirstOrDefault(a => a.DocumentType == "Currency" && a.Action == AuditAction.Create);

        auditTrail.ShouldNotBeNull();
        auditTrail.NewValues.ShouldNotBeNull();
        auditTrail.NewValues.ShouldContain("[truncated]");
        auditTrail.NewValues.Length.ShouldBeLessThanOrEqualTo(16 * 1024 + 20); // 16KB + marker length + margin
    }

    [Test]
    public async Task SaveChanges_Update_JsonExcludesRowVersionAndAuditFields()
    {
        using var context = CreateContext();

        var currency = new Currency
        {
            Code = "USD",
            Name = "USD",
            Symbol = "$",
            DecimalPlaces = 2,
            RoundingPrecision = 0.01m,
            IsActive = true
        };
        context.Currencies.Add(currency);
        await context.SaveChangesAsync();

        context.ChangeTracker.Clear();

        var loaded = await context.Currencies.FindAsync(currency.Id);
        loaded.ShouldNotBeNull();
        loaded.Name = "US Dollar";

        await context.SaveChangesAsync();

        var auditTrail = context.AuditTrails
            .FirstOrDefault(a => a.DocumentType == "Currency" && a.Action == AuditAction.Update);

        auditTrail.ShouldNotBeNull();
        auditTrail.OldValues.ShouldNotBeNull();
        auditTrail.NewValues.ShouldNotBeNull();

        // Should NOT contain audit fields or RowVersion
        auditTrail.OldValues.ShouldNotContain("Created");
        auditTrail.OldValues.ShouldNotContain("CreatedBy");
        auditTrail.OldValues.ShouldNotContain("LastModified");
        auditTrail.OldValues.ShouldNotContain("LastModifiedBy");
        auditTrail.NewValues.ShouldNotContain("Created");
        auditTrail.NewValues.ShouldNotContain("CreatedBy");
        auditTrail.NewValues.ShouldNotContain("LastModified");
        auditTrail.NewValues.ShouldNotContain("LastModifiedBy");
    }

    [Test]
    public async Task SaveChanges_LongEntity_JournalEntryLine_AuditsFieldsAndLargeLongDocumentId()
    {
        using var context = CreateContext();
        const long largeId = 5_000_000_123L;

        var line = new Domain.Accounting.Entities.JournalEntryLine
        {
            Id = largeId,
            JournalEntryId = 10,
            Sequence = 1,
            AccountId = 20,
            CurrencyId = 1,
            ExchangeRate = 1m,
            Debit = 250m,
            Credit = 0m,
            Description = "Initial line"
        };

        context.JournalEntryLines.Add(line);
        await context.SaveChangesAsync();

        line.Created.ShouldBe(_fixedTime);
        line.CreatedBy.ShouldBe("42");
        line.LastModified.ShouldBe(_fixedTime);
        line.LastModifiedBy.ShouldBe("42");

        var createTrail = context.AuditTrails
            .FirstOrDefault(a => a.DocumentType == nameof(Domain.Accounting.Entities.JournalEntryLine) && a.Action == AuditAction.Create);

        createTrail.ShouldNotBeNull();
        createTrail.DocumentId.ShouldBe(largeId);
        createTrail.DocumentKey.ShouldBe(largeId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        createTrail.NewValues.ShouldNotBeNull();
        createTrail.NewValues.ShouldContain("Initial line");

        context.ChangeTracker.Clear();

        var loaded = await context.JournalEntryLines.FindAsync(largeId);
        loaded.ShouldNotBeNull();
        loaded.Debit = 500m;
        loaded.Description = "Adjusted line";
        await context.SaveChangesAsync();

        var updateTrail = context.AuditTrails
            .FirstOrDefault(a => a.DocumentType == nameof(Domain.Accounting.Entities.JournalEntryLine) && a.Action == AuditAction.Update);

        updateTrail.ShouldNotBeNull();
        updateTrail.DocumentId.ShouldBe(largeId);
        updateTrail.DocumentKey.ShouldBe(largeId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        updateTrail.OldValues.ShouldNotBeNull();
        updateTrail.OldValues.ShouldContain("250");
        updateTrail.NewValues.ShouldNotBeNull();
        updateTrail.NewValues.ShouldContain("500");
        updateTrail.FieldChanges.ShouldNotBeNull();
        updateTrail.FieldChanges.ShouldContain("Debit");
        updateTrail.FieldChanges.ShouldContain("Description");

        context.ChangeTracker.Clear();

        var toDelete = await context.JournalEntryLines.FindAsync(largeId);
        toDelete.ShouldNotBeNull();
        context.JournalEntryLines.Remove(toDelete);
        await context.SaveChangesAsync();

        var deleteTrail = context.AuditTrails
            .FirstOrDefault(a => a.DocumentType == nameof(Domain.Accounting.Entities.JournalEntryLine) && a.Action == AuditAction.Delete);

        deleteTrail.ShouldNotBeNull();
        deleteTrail.DocumentId.ShouldBe(largeId);
        deleteTrail.DocumentKey.ShouldBe(largeId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        deleteTrail.OldValues.ShouldNotBeNull();
        deleteTrail.OldValues.ShouldContain("Adjusted line");
    }

    [Test]
    public async Task SaveChanges_Notification_SkipsAuditTrailForCreateReadAndDelete_AuditsContentUpdate()
    {
        using var context = CreateContext();

        var notification = new Notification
        {
            Id = 9_000_000_001L,
            UserId = 42,
            NotificationType = NotificationType.Info,
            Title = "Original Title",
            Message = "Original Message",
            Priority = NotificationPriority.Normal,
            IsRead = false
        };

        context.Notifications.Add(notification);
        await context.SaveChangesAsync();

        notification.Created.ShouldBe(_fixedTime);
        notification.CreatedBy.ShouldBe("42");
        notification.LastModified.ShouldBe(_fixedTime);
        notification.LastModifiedBy.ShouldBe("42");

        (await context.AuditTrails.CountAsync(a => a.DocumentType == nameof(Notification))).ShouldBe(0);

        context.ChangeTracker.Clear();

        // Routine read-state update: stamps LastModified, emits NO AuditTrail row
        var loaded = await context.Notifications.FindAsync(notification.Id);
        loaded.ShouldNotBeNull();
        loaded.IsRead = true;
        loaded.ReadAt = _fixedTime.AddMinutes(5);
        await context.SaveChangesAsync();

        loaded.LastModified.ShouldBe(_fixedTime);
        loaded.LastModifiedBy.ShouldBe("42");
        (await context.AuditTrails.CountAsync(a => a.DocumentType == nameof(Notification))).ShouldBe(0);

        context.ChangeTracker.Clear();

        // Significant content/priority update: emits AuditTrail row, excluding IsRead/ReadAt
        var loadedForEdit = await context.Notifications.FindAsync(notification.Id);
        loadedForEdit.ShouldNotBeNull();
        loadedForEdit.Title = "Urgent Title";
        loadedForEdit.Priority = NotificationPriority.High;
        await context.SaveChangesAsync();

        var updateTrail = await context.AuditTrails
            .FirstOrDefaultAsync(a => a.DocumentType == nameof(Notification) && a.Action == AuditAction.Update);
        updateTrail.ShouldNotBeNull();
        updateTrail.DocumentId.ShouldBe(notification.Id);
        updateTrail.DocumentKey.ShouldBe(notification.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
        updateTrail.FieldChanges.ShouldNotBeNull();
        updateTrail.FieldChanges.ShouldContain("Title");
        updateTrail.FieldChanges.ShouldContain("Priority");

        context.ChangeTracker.Clear();

        // Routine delete: emits NO AuditTrail row
        var loadedForDelete = await context.Notifications.FindAsync(notification.Id);
        loadedForDelete.ShouldNotBeNull();
        context.Notifications.Remove(loadedForDelete);
        await context.SaveChangesAsync();

        (await context.AuditTrails.CountAsync(a => a.DocumentType == nameof(Notification) && a.Action == AuditAction.Delete)).ShouldBe(0);
    }

    [Test]
    public async Task SaveChanges_CompositeKey_RolePermission_StoresFullCompositeDocumentKeyAndNullDocumentId()
    {
        using var context = CreateContext();

        var rolePermission = new RolePermission
        {
            RoleId = 7,
            PermissionId = 99
        };

        context.RolePermissions.Add(rolePermission);
        await context.SaveChangesAsync();

        rolePermission.Created.ShouldBe(_fixedTime);
        rolePermission.CreatedBy.ShouldBe("42");
        rolePermission.LastModified.ShouldBe(_fixedTime);
        rolePermission.LastModifiedBy.ShouldBe("42");

        var createTrail = await context.AuditTrails
            .FirstOrDefaultAsync(a => a.DocumentType == nameof(RolePermission) && a.Action == AuditAction.Create);

        createTrail.ShouldNotBeNull();
        createTrail.DocumentId.ShouldBeNull();
        createTrail.DocumentKey.ShouldBe("RoleId=7;PermissionId=99");

        context.ChangeTracker.Clear();

        var loaded = await context.RolePermissions.FindAsync(7, 99);
        loaded.ShouldNotBeNull();
        context.RolePermissions.Remove(loaded);
        await context.SaveChangesAsync();

        var deleteTrail = await context.AuditTrails
            .FirstOrDefaultAsync(a => a.DocumentType == nameof(RolePermission) && a.Action == AuditAction.Delete);

        deleteTrail.ShouldNotBeNull();
        deleteTrail.DocumentId.ShouldBeNull();
        deleteTrail.DocumentKey.ShouldBe("RoleId=7;PermissionId=99");
    }
}
