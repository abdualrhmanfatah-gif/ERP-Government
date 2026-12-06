namespace ERP_Government.Application.Assets.Transfers.Common;

/// <summary>
/// One asset to move, as the caller expresses it: every destination is
/// optional, and an omitted destination is not the same request as a cleared
/// one (FR-054).
/// </summary>
/// <param name="AssetId">The asset to move.</param>
/// <param name="ToLocation">Omitted: keep the location. Cleared: empty it.</param>
/// <param name="ToEmployee">Omitted: keep the employee. Cleared: empty it.</param>
/// <param name="ToDepartment">Omitted: keep the department. Cleared: empty it.</param>
/// <param name="Notes">Free text carried onto the line.</param>
public record TransferLineInput(
    int AssetId,
    TransferTarget ToLocation = default,
    TransferTarget ToEmployee = default,
    TransferTarget ToDepartment = default,
    string? Notes = null);
