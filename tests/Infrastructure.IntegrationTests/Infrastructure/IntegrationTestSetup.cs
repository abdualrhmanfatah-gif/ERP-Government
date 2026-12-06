using ERP_Government.Infrastructure.IntegrationTests.Infrastructure;

namespace ERP_Government.Infrastructure.IntegrationTests;

/// <summary>
/// NUnit assembly-level fixture (the NUnit equivalent of xUnit's collection
/// fixture): one shared test database for the whole run.
/// </summary>
/// <remarks>
/// Lives in the root test namespace so it applies to every fixture below it.
/// The database is dropped and recreated from the current EF model once per
/// run and left in place afterwards for inspection; nothing outside
/// <c>ERP_Government_IntegrationTests</c> is ever modified.
/// </remarks>
[SetUpFixture]
public sealed class IntegrationTestSetup
{
    [OneTimeSetUp]
    public async Task CreateTestDatabase() => await TestDatabase.CreateAsync();

    [OneTimeTearDown]
    public Task LeaveTestDatabase() => Task.CompletedTask;
}
