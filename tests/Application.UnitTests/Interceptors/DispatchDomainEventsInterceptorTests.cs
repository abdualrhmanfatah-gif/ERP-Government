using System.Text.Json;
using ERP_Government.Domain.Accounting.Entities;
using ERP_Government.Domain.Common;
using ERP_Government.Domain.FinancialSettings.Entities;
using ERP_Government.Infrastructure.Data;
using ERP_Government.Infrastructure.Data.Interceptors;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Interceptors;

[TestFixture]
public class DispatchDomainEventsInterceptorTests
{
    private DbContextOptions<ApplicationDbContext> _options = null!;

    [SetUp]
    public void SetUp()
    {
        _options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .AddInterceptors(new DispatchDomainEventsInterceptor())
            .Options;
    }

    [Test]
    public async Task SaveChanges_DispatchesDomainEventsFromIntAndLongEntitiesToOutbox()
    {
        using var context = new ApplicationDbContext(_options);

        var intEntity = new Currency
        {
            Id = 101,
            Code = "USD",
            Name = "US Dollar",
            Symbol = "$",
            DecimalPlaces = 2,
            RoundingPrecision = 0.01m
        };
        intEntity.AddDomainEvent(new TestProbeDomainEvent { Tag = "int-entity", KeyValue = 101 });

        var longEntity = new JournalEntryLine
        {
            Id = 7_000_000_042L,
            JournalEntryId = 1,
            Sequence = 1,
            AccountId = 1,
            CurrencyId = 101,
            ExchangeRate = 1m,
            Debit = 100m,
            Credit = 0m
        };
        longEntity.AddDomainEvent(new TestProbeDomainEvent { Tag = "long-entity", KeyValue = 7_000_000_042L });

        context.Currencies.Add(intEntity);
        context.JournalEntryLines.Add(longEntity);
        await context.SaveChangesAsync();

        intEntity.DomainEvents.ShouldBeEmpty();
        longEntity.DomainEvents.ShouldBeEmpty();

        var outboxMessages = await context.OutboxMessages.OrderBy(m => m.Id).ToListAsync();
        outboxMessages.Count.ShouldBe(2);
        outboxMessages.ShouldAllBe(m => m.Status == OutboxMessageStatus.Pending);

        var payloads = outboxMessages
            .Select(m => JsonSerializer.Deserialize<TestProbeDomainEvent>(m.Payload, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            })!)
            .ToList();

        payloads.ShouldContain(p => p.Tag == "int-entity" && p.KeyValue == 101);
        payloads.ShouldContain(p => p.Tag == "long-entity" && p.KeyValue == 7_000_000_042L);
    }

    public sealed class TestProbeDomainEvent : BaseEvent
    {
        public string Tag { get; init; } = string.Empty;
        public long KeyValue { get; init; }
    }
}
