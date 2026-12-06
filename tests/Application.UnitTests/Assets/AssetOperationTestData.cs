using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.FinancialSettings.Common.Services;
using ERP_Government.Domain.Accounting.Entities;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Common;
using ERP_Government.Domain.Events.Assets;
using ERP_Government.Domain.FinancialSettings.Entities;
using ERP_Government.Domain.Security.Entities;
using ERP_Government.Domain.Security.Enums;
using ERP_Government.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Moq;

namespace ERP_Government.Application.UnitTests.Assets;

/// <summary>
/// Shared fixture builder for the asset-operation suites (T049).
/// </summary>
/// <remarks>
/// <para>
/// The store is a real <see cref="ApplicationDbContext"/> over the EF in-memory
/// provider, so every handler under test runs its actual LINQ, its actual
/// <c>SaveChangesAsync</c>, and its actual <see cref="DbUpdateConcurrencyException"/>
/// handling. The provider does not generate or compare <c>rowversion</c> values
/// (it has no store-side token), so <see cref="RowVersionSimulator"/> stamps one the
/// way SQL Server does: every added or modified row gets a fresh token on every save.
/// Without it the <c>RowVersion</c> guards the lifecycle relies on could never fire.
/// </para>
/// <para>
/// The 23 target tables (data-model §1) are seeded through the typed helpers below for
/// the entities that exist today. The tables whose entity type has not landed yet are
/// reached through <see cref="Seed{TEntity}"/> / <see cref="Table{TEntity}"/>, which
/// work against the EF model the moment the owning story registers its type — a later
/// story only adds its own entity, never a change here.
/// </para>
/// </remarks>
public sealed class AssetOperationTestData : IDisposable
{
    /// <summary>The document kind <see cref="IDocumentSequenceService"/> numbers operations under (FR-011).</summary>
    public const string OperationDocumentType = "AssetOperation";

    /// <summary>
    /// The effective date the reversal tests pass (R13): inside the seeded fiscal
    /// period, deliberately unlike the operations' own <c>2026-03-01</c> date, so the
    /// tests prove the reversal is dated independently of the original.
    /// </summary>
    public static readonly DateOnly ReversalDate = new(2026, 1, 15);

    /// <summary>The outbox <c>TypeName</c> of the posting request (FR-014d).</summary>
    public const string RequestTypeName =
        "ERP_Government.Domain.Events.Assets.AssetOperationPostingRequested, ERP-Government.Domain";

    /// <summary>The outbox <c>TypeName</c> of a ledger confirmation (FR-014d).</summary>
    public const string ConfirmationTypeName =
        "ERP_Government.Domain.Events.Accounting.JournalEntryPosted, ERP-Government.Domain";

    /// <summary>
    /// The 23 target tables of the redesign (data-model §1). Present here so a later
    /// story can see which fixtures the builder still owes.
    /// </summary>
    public static readonly string[] TargetTables =
    [
        "Assets", "AssetGroups", "AssetAttributeDefinitions", "AssetGroupAttributes", "AssetAttributeValues",
        "AssetOperations", "AssetReceipts", "AssetReceiptLines",
        "AssetRegistrations", "AssetRegistrationLines",
        "AssetTransfers", "AssetTransferLines",
        "AssetDisposals", "AssetDisposalLines",
        "AssetRevaluations", "AssetRevaluationLines",
        "AssetImpairments", "AssetImpairmentLines",
        "AssetDepreciationRuns", "AssetDepreciationLines",
        "AssetCounts", "AssetCountLines",
        "AssetOperationJournalEntries"
    ];

    private readonly HashSet<string> _deniedPermissions = new(StringComparer.Ordinal);
    private readonly HashSet<string>? _allowedPermissions;
    private int _lastOperationSequence;
    private int _lastJournalSequence;

    public AssetOperationTestData(params string[] allowedPermissions)
    {
        _allowedPermissions = allowedPermissions.Length == 0 ? null : new HashSet<string>(allowedPermissions, StringComparer.Ordinal);

        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"asset-operations-{Guid.NewGuid():N}")
            // The handlers open explicit transactions (FR-013c, FR-030). The
            // in-memory store ignores them but warns loudly; the isolation the
            // store-side execution strategies protect is proven separately.
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .AddInterceptors(new RowVersionSimulator())
            .Options;

        Context = new ApplicationDbContext(options);

        Sequence = new Mock<IDocumentSequenceService>();
        Sequence.Setup(s => s.GenerateNextNumberAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(() => Task.FromResult(NextOperationNumber()));

        Identity = new Mock<IIdentityService>();
        Identity.Setup(s => s.AuthorizeAsync(It.IsAny<int>(), It.IsAny<string>()))
            .Returns((int userId, string permissionCode) =>
            {
                AuthorizationRequests.Add((userId, permissionCode));
                return Task.FromResult(IsAuthorized(permissionCode));
            });

        SeedReferenceData();
    }

    /// <summary>The in-memory context every handler under test receives.</summary>
    public ApplicationDbContext Context { get; }

    /// <summary>The sequence service mock; returns <c>ASOP-000001</c>, <c>ASOP-000002</c>, … (FR-011).</summary>
    public Mock<IDocumentSequenceService> Sequence { get; }

    /// <summary>Permission checks the handlers asked for, in order — useful for asserting the per-type code (FR-111).</summary>
    public List<(int UserId, string PermissionCode)> AuthorizationRequests { get; } = [];

    /// <summary>The <c>IIdentityService</c> behind <see cref="AuthorizationRequests"/>. Allows everything until denied.</summary>
    public Mock<IIdentityService> Identity { get; }

    /// <summary>Reference fixture: the asset group (data-model §2.2).</summary>
    public AssetGroup Group { get; private set; } = null!;

    /// <summary>Reference fixture: the fiscal period every operation points at (FR-017).</summary>
    public FiscalPeriod FiscalPeriod { get; private set; } = null!;

    /// <summary>Reference fixture: the account a group's posting would land on (data-model §2).</summary>
    public Account Account { get; private set; } = null!;

    /// <summary>Reference fixture: the individual asset lines bind to (FR-016).</summary>
    public Asset Asset { get; private set; } = null!;

    /// <summary>Denies one permission code; everything else stays allowed.</summary>
    public void Deny(string permissionCode) => _deniedPermissions.Add(permissionCode);

    /// <summary>Builds an <see cref="IUser"/> whose <c>Id</c> is the given one.</summary>
    public static IUser User(int id)
    {
        var mock = new Mock<IUser>();
        mock.SetupGet(u => u.Id).Returns(id);
        return mock.Object;
    }

    /// <summary>The next document number, shared by the sequence mock and <see cref="Operation"/>.</summary>
    public string NextOperationNumber() =>
        $"ASOP-{System.Threading.Interlocked.Increment(ref _lastOperationSequence):D6}";

    /// <summary>
    /// Seeds one operation and returns it, tracked by <see cref="Context"/>.
    /// </summary>
    /// <param name="type">The operation type; drives the permission code and the ledger-effect decision.</param>
    /// <param name="status">The lifecycle state to seed directly — a test starts from any cell of the matrix.</param>
    /// <param name="createdBy"><c>AssetOperations.CreatedBy</c>, which the separation-of-duties rule reads (FR-113).</param>
    /// <param name="reason">Seeded for a status that already carries one.</param>
    public AssetOperation Operation(
        AssetOperationType type = AssetOperationType.Receipt,
        AssetOperationStatus status = AssetOperationStatus.Draft,
        string? createdBy = null,
        int? approvedById = null,
        int? executedById = null,
        string? reason = null)
    {
        var operation = new AssetOperation
        {
            OperationNumber = NextOperationNumber(),
            OperationType = type,
            OperationDate = new DateOnly(2026, 3, 1),
            Status = status,
            FiscalPeriodId = FiscalPeriod.Id,
            CreatedBy = createdBy,
            ApprovedById = approvedById,
            ApprovedAt = approvedById is null ? null : DateTimeOffset.UtcNow,
            ExecutedById = executedById,
            ExecutedAt = executedById is null ? null : DateTimeOffset.UtcNow,
            Reason = reason
        };

        Context.AssetOperations.Add(operation);
        Context.SaveChanges();
        return operation;
    }

    /// <summary>
    /// Gives an operation the receipt line the shared submit/execute handlers look for
    /// (FR-020: line existence is asked of whichever line tables exist today).
    /// </summary>
    public AssetReceiptLine LineFor(AssetOperation operation, Asset? asset = null)
    {
        var receipt = Context.AssetReceipts
            .FirstOrDefault(r => r.AssetOperationId == operation.Id);

        if (receipt is null)
        {
            receipt = new AssetReceipt
            {
                AssetOperationId = operation.Id,
                SourceType = AssetReceiptSource.InventoryIssue,
                LocationId = 1,
                ReceivedByEmployeeId = 1
            };
            Context.AssetReceipts.Add(receipt);
            Context.SaveChanges();
        }

        var line = new AssetReceiptLine
        {
            AssetOperationId = operation.Id,
            LineNumber = Context.AssetReceiptLines.Count(l => l.AssetOperationId == operation.Id) + 1,
            Description = "وحدة مستلمة",
            Asset = asset
        };

        Context.AssetReceiptLines.Add(line);
        Context.SaveChanges();
        return line;
    }

    /// <summary>Records a decision in the permanent approval history (FR-013b).</summary>
    public ApprovalHistory Decision(
        AssetOperation operation,
        ApprovalAction action,
        int approverUserId,
        string? reason = null,
        int approvalStep = 1)
    {
        var history = new ApprovalHistory
        {
            DocumentType = ERP_Government.Application.Assets.Operations.Common.AssetOperationHistory.DocumentType,
            DocumentId = operation.Id,
            ApprovalStep = approvalStep,
            Action = action,
            ApproverUserId = approverUserId,
            RequiredRole = string.Empty,
            Decision = action.ToString(),
            DecisionAt = DateTimeOffset.UtcNow,
            Reason = reason,
            EvaluationSnapshot = "{}"
        };

        Context.ApprovalHistory.Add(history);
        Context.SaveChanges();
        return history;
    }

    /// <summary>Seeds the operation's posting-request outbox message (data-model §17.2).</summary>
    public OutboxMessage PostingRequest(
        AssetOperation operation,
        OutboxMessageStatus status = OutboxMessageStatus.Pending,
        string? payload = null,
        string? rawError = null) =>
        Message(RequestTypeName, operation.Id.ToString(),
            payload ?? RequestPayload(operation.Id), status, rawError);

    /// <summary>
    /// Seeds a <c>JournalEntryPosted</c> confirmation: resolved on the journal's
    /// aggregate id, its payload verified against the journal and the operation
    /// (FR-014d).
    /// </summary>
    public OutboxMessage Confirmation(
        AssetOperation operation,
        JournalEntry journal,
        OutboxMessageStatus status = OutboxMessageStatus.Processed,
        string? payload = null,
        string? rawError = null) =>
        Message(ConfirmationTypeName, journal.Id.ToString(),
            payload ?? ConfirmationPayload(journal.Id, sourceId: operation.Id), status, rawError);

    /// <summary>Seeds any outbox message verbatim — the seam for compound-key mismatch cases (FR-014d).</summary>
    public OutboxMessage Message(
        string typeName,
        string aggregateId,
        string payload,
        OutboxMessageStatus status = OutboxMessageStatus.Pending,
        string? rawError = null)
    {
        var message = new OutboxMessage
        {
            TypeName = typeName,
            AggregateId = aggregateId,
            Payload = payload,
            Status = status,
            ErrorMessage = rawError,
            RetryCount = status == OutboxMessageStatus.Failed ? 5 : 0,
            LastAttemptAt = status == OutboxMessageStatus.Pending ? null : DateTimeOffset.UtcNow.AddMinutes(-1)
        };

        Context.OutboxMessages.Add(message);
        Context.SaveChanges();
        return message;
    }

    /// <summary>
    /// Seeds the committed ledger entry for one required effect, found later through the
    /// stable source tuple <c>(AssetOperation, operationId, attempt, Create|Reverse)</c>.
    /// </summary>
    public JournalEntry LedgerEntry(
        AssetOperation operation,
        AssetJournalEntryType effect,
        int? sourceIdOverride = null,
        string sourceType = AssetOperationLedgerSource.SourceType,
        string sourceOperation = AssetOperationLedgerSource.Create)
    {
        var entry = new JournalEntry
        {
            EntryNumber = $"JE-{System.Threading.Interlocked.Increment(ref _lastJournalSequence):D6}",
            DocumentDate = operation.OperationDate,
            PeriodId = FiscalPeriod.Id,
            FiscalYearId = FiscalPeriod.FiscalYearId,
            IsSystemGenerated = true,
            SourceType = sourceType,
            SourceId = sourceIdOverride ?? operation.Id,
            SourceAttempt = AssetOperationLedgerSource.AttemptFor(effect),
            SourceOperation = sourceOperation
        };

        Context.JournalEntries.Add(entry);
        Context.SaveChanges();
        return entry;
    }

    /// <summary>Seeds the produced-entry link row between an operation and a journal (FR-091).</summary>
    public AssetOperationJournalEntry Link(
        AssetOperation operation,
        JournalEntry journal,
        AssetJournalEntryType effect)
    {
        var link = new AssetOperationJournalEntry
        {
            AssetOperationId = operation.Id,
            JournalEntryId = journal.Id,
            LinkPurpose = AssetJournalLinkPurpose.ProducedEntry,
            JournalEntryType = effect
        };

        Context.AssetOperationJournalEntries.Add(link);
        Context.SaveChanges();
        return link;
    }

    /// <summary>
    /// The request payload as the outbox interceptor serialises it; <paramref name="effect"/>
    /// is the raw <see cref="AssetJournalEntryType"/> value.
    /// </summary>
    public static string RequestPayload(int operationId, int effect = 0, int attempt = 1) =>
        $"{{\"sourceEntityId\":{operationId},\"sourceEntityType\":\"AssetOperation\"," +
        $"\"assetOperationId\":{operationId},\"effect\":{effect},\"sourceAttempt\":{attempt}," +
        "\"sourceOperation\":\"Create\"}";

    /// <summary>
    /// A confirmation payload with every field the resolver verifies; passing
    /// <c>null</c> omits the field so a test can exercise a payload missing that part.
    /// </summary>
    public static string ConfirmationPayload(
        int journalId,
        int? sourceId = null,
        int? attempt = 1,
        string? sourceType = AssetOperationLedgerSource.SourceType,
        string? sourceOperation = AssetOperationLedgerSource.Create)
    {
        var source = sourceId is null ? null : $"\"sourceId\":{sourceId},";
        var attemptPart = attempt is null ? null : $"\"sourceAttempt\":{attempt},";
        var typePart = sourceType is null ? null : $"\"sourceType\":\"{sourceType}\",";
        var operationPart = sourceOperation is null ? null : $"\"sourceOperation\":\"{sourceOperation}\",";

        return "{\"sourceEntityId\":" + journalId + ",\"journalEntryId\":" + journalId +
               ",\"journalId\":" + journalId + "," +
               (typePart ?? string.Empty) + (source ?? string.Empty) +
               (attemptPart ?? string.Empty) + (operationPart ?? string.Empty) +
               "\"handledBy\":\"JournalEntryPostedHandler\"}";
    }

    /// <summary>
    /// Seeds rows of any entity type already registered in the model. This is the seam for
    /// the tables whose entity has not landed yet: the story adds its type, then seeds here.
    /// </summary>
    public void Seed<TEntity>(params TEntity[] rows) where TEntity : class
    {
        Context.Set<TEntity>().AddRange(rows);
        Context.SaveChanges();
    }

    /// <summary>Reads a table back for assertions; works for every registered entity type.</summary>
    public List<TEntity> Table<TEntity>() where TEntity : class =>
        Context.Set<TEntity>().ToList();

    public void Dispose() => Context.Dispose();

    private bool IsAuthorized(string permissionCode) =>
        !_deniedPermissions.Contains(permissionCode)
        && (_allowedPermissions is null || _allowedPermissions.Contains(permissionCode));

    private void SeedReferenceData()
    {
        Group = new AssetGroup
        {
            Code = "GRP-001",
            Name = "معدات مكتبية",
            AssetCategory = "أجهزة",
            AssetAccount = Account = new Account { Code = "1600", Name = "الأصول الثابتة" }
        };

        FiscalPeriod = new FiscalPeriod
        {
            FiscalYearId = 1,
            PeriodNumber = 1,
            Name = "2026-01",
            StartDate = new DateOnly(2026, 1, 1),
            EndDate = new DateOnly(2026, 1, 31)
        };

        Asset = new Asset
        {
            Code = "AST-000001",
            Name = "حاسب آلي مكتبي",
            AssetGroup = Group
        };

        Context.AssetGroups.Add(Group);
        Context.FiscalPeriods.Add(FiscalPeriod);
        Context.Assets.Add(Asset);
        Context.SaveChanges();
    }
}

/// <summary>
/// Stamps a <c>rowversion</c> on every added or modified row, the way the SQL Server
/// provider does. The EF in-memory provider has no store-side token, so without this
/// the <c>RowVersion</c> guards under test would compare identical values forever and
/// the concurrency rules of FR-013/FR-013a could never be observed.
/// </summary>
internal sealed class RowVersionSimulator : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(
        DbContextEventData eventData, InterceptionResult<int> result)
    {
        Stamp(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        Stamp(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private static void Stamp(DbContext? context)
    {
        if (context is null)
            return;

        foreach (var entry in context.ChangeTracker.Entries()
                     .Where(e => e.State is EntityState.Added or EntityState.Modified))
        {
            if (entry.Metadata.FindProperty("RowVersion") is null)
                continue;

            var property = entry.Property("RowVersion");
            var current = property.CurrentValue as byte[] ?? [];
            var next = new byte[current.Length == 0 ? 4 : current.Length];
            for (var i = 0; i < next.Length; i++)
                next[i] = (byte)(i < current.Length ? current[i] + 1 : 1);

            property.CurrentValue = next;
            if (entry.State == EntityState.Modified)
                property.IsModified = true;
        }
    }
}
