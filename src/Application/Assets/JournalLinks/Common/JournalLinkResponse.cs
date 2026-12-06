using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Accounting.Enums;

namespace ERP_Government.Application.Assets.JournalLinks.Common;

/// <summary>
/// One link between an operation and a journal entry (FR-091), in whichever of the two
/// shapes it was written: a produced entry with no allocation detail (FR-092), or an
/// allocation carrying its four fields (FR-093).
/// </summary>
public record JournalLinkResponse(
    int Id,
    int AssetOperationId,
    int JournalEntryId,
    string? EntryNumber,
    EntryStatus? EntryStatus,
    AssetJournalLinkPurpose LinkPurpose,
    AssetJournalEntryType JournalEntryType,
    long? JournalEntryLineId,
    string? JournalEntryLineAccountCode,
    int? AssetRegistrationLineId,
    string? AssetCode,
    AssetAllocationRole? AllocationRole,
    decimal? AllocatedBaseAmount,
    int OperationCountOnEntry);

public record OperationJournalLinksResponse(
    int AssetOperationId,
    IReadOnlyList<JournalLinkResponse> Links,
    decimal TotalAllocatedBaseAmount,
    bool IsLinkedToSharedEntry);
