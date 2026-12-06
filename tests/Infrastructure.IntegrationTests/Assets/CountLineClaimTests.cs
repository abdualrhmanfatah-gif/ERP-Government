using ERP_Government.Application.Accounting.Common.Interfaces;
using ERP_Government.Application.Assets.Operations.Commands.CancelOperation;
using ERP_Government.Application.Assets.Registrations.Commands.AddRegistrationLine;
using ERP_Government.Application.Assets.Registrations.Commands.ExecuteRegistration;
using ERP_Government.Application.Assets.Registrations.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.FinancialSettings.Common.Services;
using ERP_Government.Domain.Accounting.Entities;
using ERP_Government.Domain.Accounting.Enums;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.FinancialSettings.Entities;
using ERP_Government.Domain.FinancialSettings.Enums;
using ERP_Government.Domain.Inventory.Entities;
using ERP_Government.Domain.Organization.Entities;
using ERP_Government.Domain.Security.Entities;
using ERP_Government.Infrastructure.Data;
using ERP_Government.Infrastructure.IntegrationTests.Infrastructure;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using static ERP_Government.Application.Common.Security.PermissionCodes;

namespace ERP_Government.Infrastructure.IntegrationTests.Assets;

/// <summary>
/// FR-039c, R09 — the count-line registration claim against real SQL Server: two
/// concurrent link attempts on one unregistered-found line release exactly one card,
/// cancelling the claimer releases the line, and execution refuses a claim that
/// points somewhere else.
/// </summary>
[TestFixture]
public sealed class CountLineClaimTests : IntegrationTestBase
{
    /// <summary>Thread-safe card codes so concurrent attempts never collide (AST-000081, …).</summary>
    private sealed class StubSequence : IDocumentSequenceService
    {
        private static int _next = 80;

        public Task<string> GenerateNextNumberAsync(string documentType, CancellationToken cancellationToken = default) =>
            Task.FromResult($"AST-{Interlocked.Increment(ref _next):D6}");
    }

    private sealed class TestUser(int id) : IUser
    {
        public int? Id => id;
        public List<string>? Roles => null;
        public List<string>? Permissions => null;
    }

    private sealed class TestIdentityService : IIdentityService
    {
        public Task<bool> AuthorizeAsync(int userId, string policyName) =>
            Task.FromResult(policyName == AssetRegistrationsCancel);

        public Task<bool> IsInRoleAsync(int userId, string role) =>
            Task.FromResult(false);

        public Task<string?> GetUserNameAsync(int userId) =>
            Task.FromResult<string?>("claim-user");

        public Task<(Result Result, int UserId)> CreateUserAsync(string userName, string password) =>
            Task.FromResult((Result.Success(), 0));

        public Task<Result> DeleteUserAsync(int userId) =>
            Task.FromResult(Result.Success());
    }

    private ApplicationDbContext _context = null!;
    private AddRegistrationLineCommandHandler _addHandler = null!;
    private int _groupId;
    private Location _location = null!;
    private Account _counterAccount = null!;

    [SetUp]
    public async Task SeedBaseAsync()
    {
        _context = TestDatabase.CreateContext();
        _addHandler = new AddRegistrationLineCommandHandler(_context, new StubSequence());

        _location = new Location { Code = "LOC-CLM-1", Name = "موقع الجرد" };
        var unit = new OrganizationalUnit { Code = "OU-CLM-1", Name = "وحدة الجرد" };
        var group = new AssetGroup
        {
            Code = "GRP-CLM-1",
            Name = "مجموعة الجرد",
            AssetCategory = "أجهزة"
        };
        _counterAccount = new Account { Code = "1600-CLM", Name = "أجل الأصول", AccountGroupId = 0, IsPostable = true };
        var accountGroup = new AccountGroup
        {
            Code = "AG-CLM-1",
            Name = "مجموعة أصول الجرد",
            Type = AccountGroupType.Asset,
            NormalBalance = NormalBalanceType.Debit
        };
        var currency = new Currency { Code = "SAR", Name = "ريال سعودي", IsBase = true, IsActive = true };
        _context.AccountGroups.Add(accountGroup);
        await _context.SaveChangesAsync();
        _counterAccount.AccountGroupId = accountGroup.Id;
        _context.AddRange(_location, unit, group, _counterAccount, currency);
        await _context.SaveChangesAsync();
        _groupId = group.Id;
    }

    [TearDown]
    public async Task DisposeContextAsync() => await _context.DisposeAsync();

    /// <summary>A completed, reviewed count document holding one unregistered-found line.</summary>
    private async Task<(int countOperationId, int countLineId, int reviewerId)> SeedCountAsync()
    {
        var role = new SecurityRole { Code = "ROLE-CLM", Name = "الجرد", IsActive = true };
        _context.SecurityRoles.Add(role);
        await _context.SaveChangesAsync();

        var reviewer = new User { Login = "claim-reviewer", RoleId = role.Id, IsActive = true };
        _context.Users.Add(reviewer);
        await _context.SaveChangesAsync();

        var countOperation = new AssetOperation
        {
            OperationNumber = "ASOP-CNT-000001",
            OperationType = AssetOperationType.Count,
            OperationDate = TestDataSeeder.DocumentDate,
            Status = AssetOperationStatus.Completed,
            ApprovedById = reviewer.Id
        };
        _context.AssetOperations.Add(countOperation);
        await _context.SaveChangesAsync();

        _context.AssetCounts.Add(new AssetCount
        {
            AssetOperationId = countOperation.Id,
            CountType = AssetCountType.Comprehensive,
            LocationId = _location.Id,
            ResolvedScopeLabel = "موقع الجرد",
            SnapshotAt = DateTimeOffset.UtcNow,
            StartedAt = DateTimeOffset.UtcNow,
            CompletedAt = DateTimeOffset.UtcNow,
            ReviewedById = reviewer.Id,
            ReviewedAt = DateTimeOffset.UtcNow
        });
        _context.AssetCountLines.Add(new AssetCountLine
        {
            AssetOperationId = countOperation.Id,
            LineNumber = 1,
            UnregisteredDescription = "كرسي ينتهي",
            PhysicalLocationId = _location.Id,
            PhysicalCondition = AssetCondition.Serviceable,
            FoundState = AssetCountFoundState.Found,
            CountedById = reviewer.Id,
            CountedAt = DateTimeOffset.UtcNow
        });
        await _context.SaveChangesAsync();

        var lineId = await _context.AssetCountLines
            .Where(l => l.AssetOperationId == countOperation.Id)
            .Select(l => (int?)l.Id)
            .SingleAsync();
        return (countOperation.Id, lineId!.Value, reviewer.Id);
    }

    /// <summary>A registration document ready to receive a count-source line.</summary>
    private async Task<int> SeedRegistrationOperationAsync(string number)
    {
        var operation = new AssetOperation
        {
            OperationNumber = number,
            OperationType = AssetOperationType.Registration,
            OperationDate = TestDataSeeder.DocumentDate,
            Status = AssetOperationStatus.Approved
        };
        _context.AssetOperations.Add(operation);
        await _context.SaveChangesAsync();

        _context.AssetRegistrations.Add(new AssetRegistration
        {
            AssetOperationId = operation.Id,
            SourceType = AssetRegistrationSource.Count,
            AccountingMode = AccountingMode.CreateEntry,
            CounterAccountId = _counterAccount.Id
        });
        await _context.SaveChangesAsync();

        return operation.Id;
    }

    private AddRegistrationLineCommand AddLineCommand(
        int operationId, int countLineId, int groupId) => new(
        operationId,
        AssetId: null,
        SourceAssetReceiptLineId: null,
        SourceCountLineId: countLineId,
        AssetGroupId: groupId,
        AssetAcquisitionType.Purchase,
        AcquisitionDate: TestDataSeeder.DocumentDate,
        SourcePartyId: null,
        DocumentNumber: null,
        CurrencyId: BaseCurrencyId(),
        PurchaseCost: 1000m,
        AdditionalCosts: 0m,
        MeasurementAmount: null,
        ExchangeRate: null,
        ExchangeRateDate: null,
        AccumulatedDepreciation: 0m,
        AccumulatedImpairment: 0m,
        ResidualValueBaseAmount: null,
        AvailableForUseDate: null,
        Notes: null);

    private int BaseCurrencyId() =>
        _context.Currencies.First(c => c.IsBase && c.IsActive).Id;

    [Test]
    public async Task ConcurrentAddsOnOneCountLine_CreateExactlyOneCard()
    {
        var (countOperationId, countLineId, _) = await SeedCountAsync();
        var first = await SeedRegistrationOperationAsync("ASOP-REG-000001");
        var second = await SeedRegistrationOperationAsync("ASOP-REG-000002");

        var attempts = new[]
        {
            (first, countLineId),
            (second, countLineId)
        }.Select(async attempt =>
        {
            await using var context = TestDatabase.CreateContext();
            var handler = new AddRegistrationLineCommandHandler(context, new StubSequence());
            var outcome = await handler.Handle(
                AddLineCommand(attempt.Item1, attempt.Item2, _groupId),
                CancellationToken.None);
            return (operationId: attempt.Item1, outcome);
        });
        var results = await Task.WhenAll(attempts);

        results.Count(r => r.outcome.Succeeded).ShouldBe(1);
        var loser = results.Single(r => !r.outcome.Succeeded);
        loser.outcome.Code.ShouldBe(ErrorCodes.Assets.CountLineAlreadyRegistered);
        loser.outcome.Category.ShouldBe(ErrorCategory.Conflict);
        loser.outcome.Message.ShouldNotBeNull();
        loser.outcome.Message.ShouldContain("هذا الموجود غير المسجَّل");

        var claimedLine = await _context.AssetCountLines
            .AsNoTracking().SingleAsync(l => l.Id == countLineId);
        claimedLine.AssetRegistrationOperationId
            .ShouldBe(results.Single(r => r.outcome.Succeeded).operationId);

        // One attempt created a card; the loser created nothing at all.
        var cards = await _context.Assets.AsNoTracking()
            .Where(a => a.AssetGroupId == _groupId).ToListAsync();
        cards.Count.ShouldBe(1);
        (await _context.AssetRegistrationLines.AsNoTracking()
            .Where(l => l.SourceCountLineId == countLineId).ToListAsync())
            .Count.ShouldBe(1);
    }

    [Test]
    public async Task CancellingTheRegistrationThatHoldsTheClaim_ReleasesTheLine()
    {
        var (_, countLineId, reviewer) = await SeedCountAsync();
        var claimer = await SeedRegistrationOperationAsync("ASOP-REG-000010");

        var claim = await _addHandler.Handle(
            AddLineCommand(claimer, countLineId, _groupId), CancellationToken.None);
        claim.Succeeded.ShouldBeTrue(claim.Message);

        (await _context.AssetCountLines.AsNoTracking().SingleAsync(l => l.Id == countLineId))
            .AssetRegistrationOperationId.ShouldBe(claimer);

        var cancel = new CancelOperationCommandHandler(
            _context,
            new TestIdentityService(),
            new TestUser(reviewer));
        var cancelled = await cancel.Handle(
            new CancelOperationCommand(claimer, [], "توسيع نطاق التسجيل"),
            CancellationToken.None);
        cancelled.Succeeded.ShouldBeTrue(cancelled.Message);

        (await _context.AssetCountLines.AsNoTracking().SingleAsync(l => l.Id == countLineId))
            .AssetRegistrationOperationId.ShouldBeNull();

        var retried = new AddRegistrationLineCommandHandler(
            TestDatabase.CreateContext(), new StubSequence());
        var secondAdd = await retried.Handle(
            AddLineCommand(await SeedRegistrationOperationAsync("ASOP-REG-000011"),
                countLineId, _groupId),
            CancellationToken.None);
        secondAdd.Succeeded.ShouldBeTrue(secondAdd.Message);
        var cards = await _context.Assets.AsNoTracking()
            .Where(a => a.AssetGroupId == _groupId)
            .ToListAsync();
        // Asset-card lifecycle decision: the retry re-links the SAME card the
        // cancelled document created instead of creating a duplicate one, and the
        // card itself stays Draft — recognition, not the settlement, completes it.
        cards.Count.ShouldBe(1);
        cards.Single().Status.ShouldBe(AssetAssetStatus.Draft);
        (await _context.AssetRegistrationLines.AsNoTracking()
            .Where(l => l.SourceCountLineId == countLineId)
            .Select(l => l.AssetId)
            .ToListAsync())
            .Distinct()
            .ShouldHaveSingleItem();
    }

    [Test]
    public async Task ExecuteRefusesARegistrationWhoseCountLineClaimPointsElsewhere()
    {
        var (countOperationId, countLineId, reviewerId) = await SeedCountAsync();
        var owner = await SeedRegistrationOperationAsync("ASOP-REG-000020");
        var rival = await SeedRegistrationOperationAsync("ASOP-REG-000021");

        // The owner linked its line lawfully (it claimed the count line and named its
        // card on it). With the card persisted on the line, a claim and a card travel
        // together in one transaction — so the execution-time re-check now guards a
        // legacy/defensive state, which this test forces raw (bypassing the CAS):
        // a foreign claim over an asset-less line.
        var add = await _addHandler.Handle(
            AddLineCommand(owner, countLineId, _groupId), CancellationToken.None);
        add.Succeeded.ShouldBeTrue(add.Message);

        // Force the pointer raw to represent a claim that slipped past the gate,
        // and strip the card name to the pre-decision shape the re-check guards.
        await using (var fresh = TestDatabase.CreateContext())
        {
            await fresh.AssetCountLines
                .Where(l => l.Id == countLineId)
                .ExecuteUpdateAsync(
                    u => u.SetProperty(l => l.AssetRegistrationOperationId, rival)
                        .SetProperty(l => l.AssetId, (int?)null),
                    CancellationToken.None);
        }

        await using var executeContext = TestDatabase.CreateContext();
        var execute = new ExecuteRegistrationCommandHandler(
            executeContext, new TestUser(reviewerId), new StubExchangeRateResolver());
        var result = await execute.Handle(
            new ExecuteRegistrationCommand(owner), CancellationToken.None);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.CountLineAlreadyRegistered);
        (await _context.AssetOperations.AsNoTracking().SingleAsync(o => o.Id == owner))
            .Status.ShouldBe(AssetOperationStatus.Approved);
    }

    private sealed class StubExchangeRateResolver : IExchangeRateResolver
    {
        public Task<EffectiveRate?> GetEffectiveRateAsync(
            int baseCurrencyId, int currencyId, DateOnly date,
            ExchangeRateType rateType, CancellationToken ct = default) =>
            Task.FromResult<EffectiveRate?>(
                new EffectiveRate(1m, date, IsDefaultBase: false));
    }
}
