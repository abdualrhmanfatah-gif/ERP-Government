namespace ERP_Government.Infrastructure.IntegrationTests.Infrastructure;

/// <summary>
/// Per-test isolation: Respawn wipes every row before each test so tests are
/// independently seeded and cannot leak state into one another.
/// </summary>
public abstract class IntegrationTestBase
{
    [SetUp]
    public async Task ResetDatabaseAsync() => await TestDatabase.ResetAsync();
}
