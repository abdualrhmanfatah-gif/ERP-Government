using ERP_Government.Domain.Assets.Entities;

namespace ERP_Government.Application.Assets.Transfers.Common;

/// <summary>
/// The two rules every transfer writer shares (FR-053, FR-054): a destination
/// the caller did not express is the card's own value, and at least one of the
/// three custody dimensions must differ for the document to mean anything.
/// </summary>
internal static class TransferLineFactory
{
    /// <summary>
    /// The destination the line stores: an omitted destination materialises as
    /// the card's current value (leave it alone), a cleared one as <see
    /// langword="null"/> (empty the assignment), and a set one as itself.
    /// </summary>
    public static (int? LocationId, int? EmployeeId, int? DepartmentId) Resolve(
        int? fromLocationId,
        int? fromEmployeeId,
        int? fromDepartmentId,
        TransferLineInput input) =>
        (
            input.ToLocation.IsSpecified ? input.ToLocation.Value : fromLocationId,
            input.ToEmployee.IsSpecified ? input.ToEmployee.Value : fromEmployeeId,
            input.ToDepartment.IsSpecified ? input.ToDepartment.Value : fromDepartmentId);

    /// <summary>FR-053: the document must change at least one custody dimension.</summary>
    public static bool ChangesAnyDimension(
        int? fromLocationId, int? fromEmployeeId, int? fromDepartmentId,
        int? toLocationId, int? toEmployeeId, int? toDepartmentId) =>
        toLocationId != fromLocationId
        || toEmployeeId != fromEmployeeId
        || toDepartmentId != fromDepartmentId;
}
