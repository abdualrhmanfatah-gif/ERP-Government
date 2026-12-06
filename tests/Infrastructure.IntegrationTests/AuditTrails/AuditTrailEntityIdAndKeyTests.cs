using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Domain.Accounting.Entities;
using ERP_Government.Domain.FinancialSettings.Entities;
using ERP_Government.Domain.Security.Entities;
using ERP_Government.Domain.Security.Enums;
using ERP_Government.Infrastructure.Data;
using ERP_Government.Infrastructure.Data.Interceptors;
using ERP_Government.Infrastructure.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Shouldly;

namespace ERP_Government.Infrastructure.IntegrationTests.AuditTrails;

/// <summary>
/// Real SQL Server proof tests verifying that SQL Server-generated IDENTITY keys
/// (both <c>int</c> and <c>long</c>), composite keys, Notification policy filtering,
/// JournalEntryLine detail auditing, and Outbox domain event dispatch work end-to-end.
/// </summary>
[TestFixture]
public class AuditTrailEntityIdAndKeyTests : IntegrationTestBase
{
    private static ApplicationDbContext CreateAuditedContext(int userId)
    {
        var interceptors = new ISaveChangesInterceptor[]
        {
            new ImmutableEntityConstraint(),
            new AuditableEntityInterceptor(new TestUser(userId), TimeProvider.System, new TestRequestContext()),
            new DispatchDomainEventsInterceptor(),
        };

        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(TestDatabase.ConnectionString)
            .AddInterceptors(interceptors)
            .ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning))
            .Options;

        return new ApplicationDbContext(options);
    }

    private static async Task<(int UserId, int RoleId, int PermissionId)> SeedActorAsync()
    {
        await using var ctx = TestDatabase.CreateContext();

        var role = new SecurityRole
        {
            Code = "AUD-ROLE",
            Name = "Audit Test Role",
            RoleLevel = RoleLevel.System,
            IsActive = true
        };
        var permission = new SecurityPermission
        {
            Module = "Security",
            Action = "AuditTest",
            Code = "Security.AuditTest",
            Name = "Audit Test Permission",
            IsActive = true
        };
        ctx.AddRange(role, permission);
        await ctx.SaveChangesAsync();

        var user = new User
        {
            Login = "audit.tester",
            RoleId = role.Id,
            IsActive = true
        };
        ctx.Users.Add(user);
        await ctx.SaveChangesAsync();

        return (user.Id, role.Id, permission.Id);
    }

    [Test]
    public async Task SqlServerIdentityInsert_IntAndLong_RecordsFinalPositiveDocumentIdAndJsonId()
    {
        var linkSeed = await TestDataSeeder.SeedLinkTargetsAsync();
        var (userId, _, _) = await SeedActorAsync();

        await using var ctx = CreateAuditedContext(userId);

        // 1. int IDENTITY entity
        var currency = new Currency
        {
            Code = "AUD",
            Name = "Audit Currency",
            Symbol = "A",
            DecimalPlaces = 2,
            RoundingPrecision = 0.01m,
            IsActive = true
        };
        ctx.Currencies.Add(currency);

        // 2. long IDENTITY entity
        var line = new JournalEntryLine
        {
            JournalEntryId = linkSeed.JournalEntryId,
            Sequence = 2,
            AccountId = linkSeed.Accounting.CreditAccountId,
            CurrencyId = linkSeed.Accounting.CurrencyId,
            ExchangeRate = 1m,
            Debit = 0m,
            Credit = 1000m,
            Description = "Credit balancing line"
        };
        ctx.JournalEntryLines.Add(line);

        await ctx.SaveChangesAsync();

        currency.Id.ShouldBeGreaterThan(0);
        line.Id.ShouldBeGreaterThan(0L);

        await using var verifyCtx = TestDatabase.CreateContext();

        var currencyAudit = await verifyCtx.AuditTrails
            .SingleAsync(a => a.DocumentType == nameof(Currency) && a.Action == AuditAction.Create);
        currencyAudit.DocumentId.ShouldBe(currency.Id);
        currencyAudit.DocumentKey.ShouldBe(currency.Id.ToString());
        currencyAudit.NewValues.ShouldNotBeNull();
        currencyAudit.NewValues.ShouldContain($"\"Id\":{currency.Id}");
        currencyAudit.NewValues.ShouldNotContain("-");

        var lineAudit = await verifyCtx.AuditTrails
            .SingleAsync(a => a.DocumentType == nameof(JournalEntryLine) && a.Action == AuditAction.Create);
        lineAudit.DocumentId.ShouldBe(line.Id);
        lineAudit.DocumentKey.ShouldBe(line.Id.ToString());
        lineAudit.NewValues.ShouldNotBeNull();
        lineAudit.NewValues.ShouldContain($"\"Id\":{line.Id}");

        // Modify and delete JournalEntryLine to prove full lifecycle auditing on SQL Server
        await using (var editCtx = CreateAuditedContext(userId))
        {
            var loaded = await editCtx.JournalEntryLines.FindAsync(line.Id);
            loaded.ShouldNotBeNull();
            loaded.Description = "Updated credit line";
            await editCtx.SaveChangesAsync();
        }

        await using (var deleteCtx = CreateAuditedContext(userId))
        {
            var loaded = await deleteCtx.JournalEntryLines.FindAsync(line.Id);
            loaded.ShouldNotBeNull();
            deleteCtx.JournalEntryLines.Remove(loaded);
            await deleteCtx.SaveChangesAsync();
        }

        var lineTrails = await verifyCtx.AuditTrails
            .Where(a => a.DocumentType == nameof(JournalEntryLine) && a.DocumentId == line.Id)
            .OrderBy(a => a.Id)
            .ToListAsync();
        lineTrails.Select(t => t.Action).ShouldBe([AuditAction.Create, AuditAction.Update, AuditAction.Delete]);
    }

    [Test]
    public async Task SqlServer_CompositeKey_RolePermission_PersistsAndQueriesByDocumentKey()
    {
        var (userId, roleId, permissionId) = await SeedActorAsync();
        var expectedKey = $"RoleId={roleId};PermissionId={permissionId}";

        await using (var ctx = CreateAuditedContext(userId))
        {
            ctx.RolePermissions.Add(new RolePermission
            {
                RoleId = roleId,
                PermissionId = permissionId
            });
            await ctx.SaveChangesAsync();
        }

        await using (var deleteCtx = CreateAuditedContext(userId))
        {
            var rp = await deleteCtx.RolePermissions.FindAsync(roleId, permissionId);
            rp.ShouldNotBeNull();
            deleteCtx.RolePermissions.Remove(rp);
            await deleteCtx.SaveChangesAsync();
        }

        await using var verifyCtx = TestDatabase.CreateContext();
        var trails = await verifyCtx.AuditTrails
            .Where(a => a.DocumentType == nameof(RolePermission) && a.DocumentKey == expectedKey)
            .OrderBy(a => a.Id)
            .ToListAsync();

        trails.Count.ShouldBe(2);
        trails.ShouldAllBe(t => t.DocumentId == null && t.DocumentKey == expectedKey);
        trails.Select(t => t.Action).ShouldBe([AuditAction.Create, AuditAction.Delete]);
    }

    [Test]
    public async Task SqlServer_NotificationPolicy_And_OutboxDispatch_WorkEndToEnd()
    {
        var linkSeed = await TestDataSeeder.SeedLinkTargetsAsync();
        var (userId, _, _) = await SeedActorAsync();

        long notificationId;
        await using (var ctx = CreateAuditedContext(userId))
        {
            var notification = new Notification
            {
                UserId = userId,
                NotificationType = NotificationType.Info,
                Title = "Pending Approval",
                Message = "Please review",
                Priority = NotificationPriority.Normal,
                IsRead = false
            };
            ctx.Notifications.Add(notification);
            await ctx.SaveChangesAsync();
            notificationId = notification.Id;
        }

        await using (var readCtx = CreateAuditedContext(userId))
        {
            var loaded = await readCtx.Notifications.FindAsync(notificationId);
            loaded.ShouldNotBeNull();
            loaded.IsRead = true;
            loaded.ReadAt = DateTimeOffset.UtcNow;
            await readCtx.SaveChangesAsync();
        }

        await using (var editCtx = CreateAuditedContext(userId))
        {
            var loaded = await editCtx.Notifications.FindAsync(notificationId);
            loaded.ShouldNotBeNull();
            loaded.Title = "Escalated Approval";
            loaded.Priority = NotificationPriority.High;
            await editCtx.SaveChangesAsync();
        }

        await using (var eventCtx = CreateAuditedContext(userId))
        {
            var line = await eventCtx.JournalEntryLines.FindAsync(linkSeed.JournalEntryLineId);
            line.ShouldNotBeNull();
            line.AddDomainEvent(new Domain.Events.Accounting.JournalEntryPosted
            {
                SourceEntityId = linkSeed.JournalEntryId,
                JournalEntryId = linkSeed.JournalEntryId,
                OccurredAt = DateTimeOffset.UtcNow,
                SourceType = "ProofTest"
            });
            await eventCtx.SaveChangesAsync();
        }

        await using var verifyCtx = TestDatabase.CreateContext();
        var notifTrails = await verifyCtx.AuditTrails
            .Where(a => a.DocumentType == nameof(Notification))
            .ToListAsync();

        var trail = notifTrails.ShouldHaveSingleItem();
        trail.Action.ShouldBe(AuditAction.Update);
        trail.DocumentId.ShouldBe(notificationId);
        trail.FieldChanges.ShouldNotBeNull();
        trail.FieldChanges!.ShouldContain("Title");

        var outboxRows = await verifyCtx.OutboxMessages.ToListAsync();
        outboxRows.ShouldContain(m => m.Payload.Contains("ProofTest"));
    }

    private sealed class TestUser(int id) : IUser
    {
        public int? Id => id;
        public List<string>? Roles => null;
        public List<string>? Permissions => null;
    }

    private sealed class TestRequestContext : IRequestContext
    {
        public string? Endpoint => "/api/integration-test";
        public string? Method => "POST";
        public string? IpAddress => "10.0.0.1";
    }
}
