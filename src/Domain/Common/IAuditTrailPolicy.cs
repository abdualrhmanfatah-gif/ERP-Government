namespace ERP_Government.Domain.Common;

/// <summary>
/// Separates temporal audit stamping (<see cref="IAuditableEntity"/>) from
/// generating JSON change-tracking rows in <c>AuditTrail</c>.
/// </summary>
public interface IAuditTrailPolicy
{
    bool ShouldAuditInsert => true;

    bool ShouldAuditUpdate => true;

    bool ShouldAuditDelete => true;

    bool IsPropertyExcludedFromAuditTrail(string propertyName) => false;
}
