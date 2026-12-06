using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Infrastructure.IntegrationTests.Infrastructure;
using ERP_Government.Infrastructure.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ERP_Government.Infrastructure.IntegrationTests.Outbox;

/// <summary>
/// Runs the production <see cref="OutboxProcessorService"/> against the test
/// database over a minimal hand-built DI container (no Aspire host, no Docker):
/// logging, <see cref="OutboxOptions"/>, a fresh scoped
/// <see cref="IApplicationDbContext"/> per processor cycle, and MediatR
/// registrations from this assembly so the test delivery handler resolves.
/// </summary>
internal sealed class ProcessorHost : IAsyncDisposable
{
    private readonly ServiceProvider _provider;
    private readonly OutboxProcessorService _processor;
    private bool _started;

    private ProcessorHost(int maxRetries)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(Options.Create(new OutboxOptions
        {
            PollIntervalMs = 50,
            BatchSize = 10,
            MaxRetries = maxRetries,
            RetentionDays = 7,
        }));
        services.AddScoped<IApplicationDbContext>(_ => TestDatabase.CreateContext());
        services.AddMediatR(cfg => cfg.RegisterServicesFromAssembly(typeof(TestOutboxEvent).Assembly));

        _provider = services.BuildServiceProvider();
        _processor = new OutboxProcessorService(
            _provider,
            _provider.GetRequiredService<ILogger<OutboxProcessorService>>(),
            _provider.GetRequiredService<IOptions<OutboxOptions>>());
    }

    /// <summary>Builds the host and starts the background loop.</summary>
    public static async Task<ProcessorHost> StartAsync(int maxRetries = 5)
    {
        var host = new ProcessorHost(maxRetries);
        await host._processor.StartAsync(CancellationToken.None);
        host._started = true;
        return host;
    }

    /// <summary>Stops the loop; safe to call more than once (tests stop between phases).</summary>
    public async Task StopAsync()
    {
        if (!_started)
        {
            return;
        }

        _started = false;
        await _processor.StopAsync(CancellationToken.None);
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync();
        await _provider.DisposeAsync();
    }
}
