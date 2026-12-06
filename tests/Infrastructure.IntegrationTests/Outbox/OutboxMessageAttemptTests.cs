using ERP_Government.Application.Assets.Operations.Common;
using ERP_Government.Domain.Common;
using ERP_Government.Infrastructure.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Infrastructure.IntegrationTests.Outbox;

/// <summary>
/// T014 — the outbox attempt stamp (FR-014b) and manual reset (FR-014c):
/// <c>LastAttemptAt</c> is null before the first attempt, stamped on every
/// attempt, kept after a failed attempt (and across the production reset), and a
/// reset message that still carries a stale lease is claimed again.
/// </summary>
/// <remarks>
/// Delivery runs through the production <see cref="ERP_Government.Infrastructure.Services.OutboxProcessorService"/>,
/// driven over <see cref="ProcessorHost"/>; only the delivery outcome is test-controlled
/// (<see cref="TestOutboxDelivery"/>).
/// </remarks>
[TestFixture]
public sealed class OutboxMessageAttemptTests : IntegrationTestBase
{
    private const int AggregateId = 7777;
    private static readonly TimeSpan StaleLeaseAge = TimeSpan.FromMinutes(10);

    [SetUp]
    public void ResetDeliveryControl() => TestOutboxDelivery.Reset();

    [Test]
    public async Task LastAttemptAt_IsNull_BeforeFirstAttempt()
    {
        var id = await InsertMessageAsync();

        var message = await ReadMessageAsync(id);
        message.Status.ShouldBe(OutboxMessageStatus.Pending);
        message.RetryCount.ShouldBe(0);
        message.LastAttemptAt.ShouldBeNull();
        message.ProcessedAt.ShouldBeNull();
        message.ErrorMessage.ShouldBeNull();
    }

    [Test]
    public async Task LastAttemptAt_IsStamped_WhenTheAttemptSucceeds()
    {
        var id = await InsertMessageAsync();

        await using (var host = await ProcessorHost.StartAsync())
        {
            var processed = await WaitForAsync(
                id, m => m.Status == OutboxMessageStatus.Processed, "successful delivery");

            processed.LastAttemptAt.ShouldNotBeNull();
            processed.LastAttemptAt!.Value.ShouldBeGreaterThanOrEqualTo(processed.CreatedAt);
            processed.ProcessedAt.ShouldNotBeNull();
            processed.LeaseExpiry.ShouldBeNull();
        }

        TestOutboxDelivery.Attempts.ShouldBe(1);
    }

    [Test]
    public async Task LastAttemptAt_KeepsItsValue_AfterAFailedAttempt()
    {
        TestOutboxDelivery.FailDelivery = true;
        var id = await InsertMessageAsync();

        OutboxMessage failed;
        await using (var host = await ProcessorHost.StartAsync(maxRetries: 1))
        {
            failed = await WaitForAsync(
                id, m => m.Status == OutboxMessageStatus.Failed, "terminal failure");
            await host.StopAsync();
        }

        failed.RetryCount.ShouldBe(1);
        failed.ErrorMessage.ShouldNotBeNull();
        failed.NextRetryAt.ShouldBeNull();
        var attemptTime = failed.LastAttemptAt ??
            throw new InvalidOperationException("LastAttemptAt was not stamped on the failed attempt.");

        // A failure must not erase the real attempt time: it survives the stop of the
        // processor, read through a fresh connection (FR-014b).
        var persisted = await ReadMessageAsync(id);
        persisted.LastAttemptAt.ShouldBe(attemptTime);
        persisted.Status.ShouldBe(OutboxMessageStatus.Failed);
    }

    [Test]
    public async Task ResetMessage_CarryingStaleLease_IsClaimedAgain_AndAttemptIsStampedAgain()
    {
        TestOutboxDelivery.FailDelivery = true;
        var id = await InsertMessageAsync();

        // Attempt 1: terminally failed (MaxRetries = 1).
        DateTimeOffset firstAttemptAt;
        await using (var host = await ProcessorHost.StartAsync(maxRetries: 1))
        {
            var failed = await WaitForAsync(
                id, m => m.Status == OutboxMessageStatus.Failed, "terminal failure");
            await host.StopAsync();
            firstAttemptAt = failed.LastAttemptAt ??
                throw new InvalidOperationException("LastAttemptAt was not stamped on the failed attempt.");
        }

        // A stale lease on the terminally failed row must not cause a claim or any
        // other processor write while it stays Failed.
        var staleLease = await SetStaleLeaseAsync(id);
        await RunProcessorForAsync(TimeSpan.FromMilliseconds(600), maxRetries: 1);

        var untouched = await ReadMessageAsync(id);
        untouched.Status.ShouldBe(OutboxMessageStatus.Failed);
        untouched.RetryCount.ShouldBe(1);
        untouched.LastAttemptAt.ShouldBe(firstAttemptAt);
        untouched.LeaseExpiry.ShouldNotBeNull();
        untouched.LeaseExpiry!.Value.ShouldBeLessThan(DateTimeOffset.UtcNow);
        untouched.LeaseExpiry.Value.ShouldBe(staleLease);

        // Manual restart through the production reset (FR-014c): status and retry
        // bookkeeping clear, the stale lease clears, and LastAttemptAt is kept.
        await using (var resetContext = TestDatabase.CreateContext())
        {
            var reset = await new AssetOperationPostingMessage(resetContext)
                .ResetFailedMessageAsync(id, CancellationToken.None);
            reset.Succeeded.ShouldBeTrue(reset.Message ?? "reset reported failure");
        }

        var resetState = await ReadMessageAsync(id);
        resetState.Status.ShouldBe(OutboxMessageStatus.Pending);
        resetState.RetryCount.ShouldBe(0);
        resetState.ErrorMessage.ShouldBeNull();
        resetState.NextRetryAt.ShouldBeNull();
        resetState.LeaseExpiry.ShouldBeNull();
        resetState.LastAttemptAt.ShouldBe(firstAttemptAt);

        // Simulate a crashed attempt's lease left behind after the reset, then let
        // the processor run: the reset message is claimed and delivered again, and
        // the attempt stamp is written for this new attempt.
        await SetStaleLeaseAsync(id);
        TestOutboxDelivery.FailDelivery = false;

        OutboxMessage claimed;
        await using (var host = await ProcessorHost.StartAsync(maxRetries: 1))
        {
            claimed = await WaitForAsync(
                id, m => m.Status == OutboxMessageStatus.Processed, "reset message claimed again");
            await host.StopAsync();
        }

        var secondAttemptAt = claimed.LastAttemptAt ??
            throw new InvalidOperationException("LastAttemptAt was not stamped on the second attempt.");
        secondAttemptAt.ShouldBeGreaterThan(firstAttemptAt);
        claimed.RetryCount.ShouldBe(0);
        claimed.LeaseExpiry.ShouldBeNull();
        TestOutboxDelivery.Attempts.ShouldBe(2);
    }

    private static async Task<int> InsertMessageAsync()
    {
        await using var context = TestDatabase.CreateContext();
        var message = new OutboxMessage
        {
            TypeName = typeof(TestOutboxEvent).AssemblyQualifiedName!,
            Payload = "{}",
            AggregateId = AggregateId.ToString(),
        };
        context.OutboxMessages.Add(message);
        await context.SaveChangesAsync();
        return message.Id;
    }

    private static async Task<OutboxMessage> ReadMessageAsync(int id)
    {
        await using var context = TestDatabase.CreateContext();
        return await context.OutboxMessages.AsNoTracking().SingleAsync(m => m.Id == id);
    }

    private static async Task<DateTimeOffset> SetStaleLeaseAsync(int id)
    {
        await using var context = TestDatabase.CreateContext();
        var message = await context.OutboxMessages.SingleAsync(m => m.Id == id);
        var staleLease = DateTimeOffset.UtcNow - StaleLeaseAge;
        message.LeaseExpiry = staleLease;
        await context.SaveChangesAsync();
        return staleLease;
    }

    private static async Task<OutboxMessage> WaitForAsync(
        int id, Func<OutboxMessage, bool> predicate, string description, int timeoutMs = 15000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        OutboxMessage? last = null;

        while (DateTime.UtcNow < deadline)
        {
            last = await ReadMessageAsync(id);
            if (predicate(last))
            {
                return last;
            }

            await Task.Delay(25);
        }

        throw new TimeoutException(
            $"Timed out waiting for {description}. " +
            $"Last observed state: Status={last?.Status}, RetryCount={last?.RetryCount}, " +
            $"LastAttemptAt={last?.LastAttemptAt:O}, NextRetryAt={last?.NextRetryAt:O}.");
    }

    private static async Task RunProcessorForAsync(TimeSpan duration, int maxRetries)
    {
        await using var host = await ProcessorHost.StartAsync(maxRetries);
        await Task.Delay(duration);
        await host.StopAsync();
    }
}
