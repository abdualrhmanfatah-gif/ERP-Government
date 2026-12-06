using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;

namespace ERP_Government.Application.FunctionalTests;

[SetUpFixture]
public class FunctionalTestSetup
{
    internal static IServiceScopeFactory ScopeFactory { get; private set; } = null!;
    internal static DatabaseResetter? DbResetter { get; private set; }
    internal static WebApiFactory? WebApplicationFactory { get; private set; }

    private static DistributedApplication? _app;

    [OneTimeSetUp]
    public async Task OneTimeSetUp()
    {
        var cts = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var cancellationToken = cts.Token;

        var builder = await DistributedApplicationTestingBuilder
            .CreateAsync<Projects.TestAppHost>(
                args: [],
                configureBuilder: (options, _) =>
                {
                    options.DisableDashboard = true;
                });

        builder.Configuration["ASPIRE_ALLOW_UNSECURED_TRANSPORT"] = "true";

        _app = await builder
            .BuildAsync(cancellationToken)
            .WaitAsync(cancellationToken);

        await _app
            .StartAsync(cancellationToken)
            .WaitAsync(cancellationToken);

        await _app.ResourceNotifications.WaitForResourceHealthyAsync(
            Services.Database, cancellationToken);

        var connectionString = (await _app.GetConnectionStringAsync(Services.Database))!;

        WebApplicationFactory = new WebApiFactory(connectionString);
        ScopeFactory = WebApplicationFactory.Services.GetRequiredService<IServiceScopeFactory>();

        // The Web host migrates and seeds the database in the background so it can
        // start serving immediately. The resetter needs the schema (and the seed it
        // was captured from) to exist, so wait for the admin row the seed writes last.
        await WaitForSeedAsync(connectionString);

        DbResetter = await DatabaseResetter.CreateAsync(connectionString);
    }

    private static async Task WaitForSeedAsync(string connectionString)
    {
        var deadline = DateTime.UtcNow.AddMinutes(5);

        while (DateTime.UtcNow < deadline)
        {
            try
            {
                await using var connection = new SqlConnection(connectionString);
                await connection.OpenAsync();

                await using var command = connection.CreateCommand();
                command.CommandText =
                    "SELECT CASE WHEN OBJECT_ID(N'[Users]') IS NOT NULL AND EXISTS (SELECT 1 FROM [Users]) THEN 1 ELSE 0 END";

                if (Convert.ToInt32(await command.ExecuteScalarAsync()) == 1)
                    return;
            }
            catch (SqlException)
            {
                // The database may not accept connections yet during first startup.
            }

            await Task.Delay(TimeSpan.FromSeconds(1));
        }

        throw new InvalidOperationException(
            "Timed out waiting for the functional test database to migrate and seed.");
    }

    [OneTimeTearDown]
    public async Task OneTimeTearDown()
    {
        if (DbResetter is not null) await DbResetter.DisposeAsync();
        if (_app is not null) await _app.DisposeAsync();
        if (WebApplicationFactory is not null) await WebApplicationFactory.DisposeAsync();
    }
}
