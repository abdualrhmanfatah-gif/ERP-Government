using MediatR;

namespace ERP_Government.Infrastructure.IntegrationTests.Outbox;

/// <summary>
/// The event the test outbox delivers. It lives in the test assembly so its
/// assembly-qualified name resolves through <c>Type.GetType</c> in
/// <see cref="ERP_Government.Infrastructure.Services.OutboxProcessorService"/>,
/// and it carries no payload so delivery is independent of the production
/// camelCase serialisation policy.
/// </summary>
public sealed class TestOutboxEvent : INotification;

/// <summary>
/// Test-controlled delivery outcome: the outbox handler either completes or
/// throws on demand, so a test can produce success, retry, and terminal-failure
/// states deterministically.
/// </summary>
public static class TestOutboxDelivery
{
    /// <summary>When true the handler throws; false the handler completes.</summary>
    public static volatile bool FailDelivery;

    /// <summary>Number of delivery attempts actually executed by the handler.</summary>
    public static int Attempts;

    public static void Reset()
    {
        FailDelivery = false;
        Interlocked.Exchange(ref Attempts, 0);
    }
}

/// <summary>Delivers <see cref="TestOutboxEvent"/> or fails it, per <see cref="TestOutboxDelivery"/>.</summary>
public sealed class TestOutboxEventHandler : INotificationHandler<TestOutboxEvent>
{
    public Task Handle(TestOutboxEvent notification, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref TestOutboxDelivery.Attempts);

        if (TestOutboxDelivery.FailDelivery)
        {
            throw new InvalidOperationException("Injected delivery failure (integration test).");
        }

        return Task.CompletedTask;
    }
}
