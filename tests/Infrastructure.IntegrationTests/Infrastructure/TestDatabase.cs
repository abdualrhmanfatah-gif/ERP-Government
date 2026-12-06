using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Infrastructure.Data;
using ERP_Government.Infrastructure.Data.Interceptors;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Respawn;

namespace ERP_Government.Infrastructure.IntegrationTests.Infrastructure;

/// <summary>
/// A dedicated SQL Server database for this test assembly, created from the
/// current EF model with <c>EnsureCreated()</c> (no Aspire host, no Docker, no
/// migrations) and wiped between tests with Respawn.
/// </summary>
/// <remarks>
/// <para>
/// <b>Database safety:</b> the development database <c>ERP_GovernmentDb</c> on the
/// same server is never touched. The catalog name is a constant, verified again
/// at runtime by reading <c>DB_NAME()</c> from the target connection before the
/// only destructive operation in this file (<c>EnsureDeleted</c>, which by
/// construction can only target that constant). See AGENTS.md, Database Safety.
/// </para>
/// <para>
/// <b>Isolation strategy — Respawn rather than per-test transactions:</b>
/// <c>CreateSystemJournalEntryCommand</c> opens its <em>own</em> transaction when
/// the caller has none, so an ambient test transaction would make it a
/// non-owning participant that never commits — every "committed together" /
/// "rolled back together" assertion would then be unverifiable. The tests
/// therefore commit for real and Respawn deletes all rows between tests, which
/// also reseeds nothing: each test seeds exactly what it needs.
/// </para>
/// </remarks>
internal static class TestDatabase
{
    /// <summary>
    /// The only database this assembly ever drops. Deliberately not a substring
    /// of, or adjacent to, the development database name.
    /// </summary>
    public const string DatabaseName = "ERP_Government_IntegrationTests";

    private const string DevelopmentDatabaseName = "ERP_GovernmentDb";
    private const string Server = @"pc-Abood\SQLEXPRESS01";

    public static string ConnectionString { get; } = new SqlConnectionStringBuilder
    {
        DataSource = Server,
        InitialCatalog = DatabaseName,
        IntegratedSecurity = true,
        MultipleActiveResultSets = true,
        TrustServerCertificate = true,
    }.ConnectionString;

    private static Respawner? _respawner;

    /// <summary>Recreates the schema from the current model, then arms the resetter.</summary>
    public static async Task CreateAsync()
    {
        if (string.Equals(DatabaseName, DevelopmentDatabaseName, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "Refusing to run: the integration-test database name equals the development database.");
        }

        // Drop (when present) and recreate the catalog through master. Targeting the
        // server first means nothing ever opens the target database before it exists
        // (which would fail with error 4060 on a fresh machine), and the only
        // destructive statement names the constant catalog — never a user input.
        await RecreateCatalogAsync();

        // Prove the connection really points at the constant catalog before building
        // the schema on top of it.
        await using (var probe = new SqlConnection(ConnectionString))
        {
            await probe.OpenAsync();
            await using var command = probe.CreateCommand();
            command.CommandText = "SELECT DB_NAME();";
            var actual = (string?)await command.ExecuteScalarAsync();
            if (!string.Equals(actual, DatabaseName, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    $"Refusing to continue: connection resolves to database '{actual}' instead of '{DatabaseName}'.");
            }
        }

        // The catalog is fresh and empty, so this materialises every table (and check
        // constraint) of the current EF model.
        await using (var context = CreateContext())
        {
            var created = await context.Database.EnsureCreatedAsync();
            if (!created)
            {
                throw new InvalidOperationException(
                    $"EnsureCreated skipped schema creation for '{DatabaseName}': the catalog was not empty after the drop.");
            }
        }

        var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync();
        try
        {
            _respawner = await Respawner.CreateAsync(connection);
        }
        finally
        {
            await connection.CloseAsync();
            await connection.DisposeAsync();
        }
    }

    private static async Task RecreateCatalogAsync()
    {
        var masterConnectionString = new SqlConnectionStringBuilder
        {
            DataSource = Server,
            InitialCatalog = "master",
            IntegratedSecurity = true,
            TrustServerCertificate = true,
        }.ConnectionString;

        await using var master = new SqlConnection(masterConnectionString);
        await master.OpenAsync();

        await using (var drop = master.CreateCommand())
        {
            drop.CommandText =
                $"IF DB_ID(N'{DatabaseName}') IS NOT NULL " +
                $"BEGIN ALTER DATABASE [{DatabaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; " +
                $"DROP DATABASE [{DatabaseName}]; END;";
            await drop.ExecuteNonQueryAsync();
        }

        await using (var create = master.CreateCommand())
        {
            create.CommandText = $"CREATE DATABASE [{DatabaseName}];";
            await create.ExecuteNonQueryAsync();
        }

        // Discard pooled connections opened against the previous catalog so the next
        // open resolves against the one just created.
        SqlConnection.ClearAllPools();
    }

    /// <summary>Deletes every row (keeps schema) — called before each test.</summary>
    public static async Task ResetAsync()
    {
        if (_respawner is null)
        {
            throw new InvalidOperationException(
                "Test database has not been created. The assembly SetUpFixture must run first.");
        }

        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync();
        await _respawner.ResetAsync(connection);
    }

    /// <summary>
    /// A fresh context over the test database with the same interceptor chain the
    /// application uses (immutability, audit, domain-events-to-outbox), optionally
    /// extended with a <see cref="FaultInjector"/>.
    /// </summary>
    public static ApplicationDbContext CreateContext(FaultInjector? faultInjector = null)
        => new(BuildOptions(faultInjector));

    public static DbContextOptions<ApplicationDbContext> BuildOptions(FaultInjector? faultInjector = null)
    {
        var interceptors = new List<ISaveChangesInterceptor>
        {
            new ImmutableEntityConstraint(),
            new AuditableEntityInterceptor(new AnonymousUser(), TimeProvider.System, new AnonymousRequestContext()),
            new DispatchDomainEventsInterceptor(),
        };

        if (faultInjector is not null)
        {
            // Last wins: the fault is evaluated after the production interceptors
            // have run, so the outbox message exists in the change tracker when a
            // fault "during outbox persistence" fires.
            interceptors.Add(faultInjector);
        }

        var builder = new DbContextOptionsBuilder<ApplicationDbContext>();
        builder.UseSqlServer(ConnectionString);
        builder.AddInterceptors(interceptors);
        builder.ConfigureWarnings(warnings => warnings.Ignore(RelationalEventId.PendingModelChangesWarning));
        return builder.Options;
    }

    private sealed class AnonymousUser : IUser
    {
        public int? Id => null;
        public List<string>? Roles => null;
        public List<string>? Permissions => null;
    }

    private sealed class AnonymousRequestContext : IRequestContext
    {
        public string? Endpoint => null;
        public string? Method => null;
        public string? IpAddress => null;
    }
}
