using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Common;
using ERP_Government.Domain.Inventory.Entities;
using ERP_Government.Domain.Organization.Entities;

namespace ERP_Government.Domain.Assets.Entities;

/// <summary>
/// The individual asset card. It holds <em>no</em> financial balance: gross cost,
/// accumulators, carrying amount, and revaluation all live on the operation lines
/// and are derived for reading (FR-005, FR-016, research D14).
/// </summary>
public class Asset : BaseAuditableEntity<int>
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public int AssetGroupId { get; set; }

    /// <summary>
    /// Inferred from the receipt source and frozen onto the card at issuance
    /// (FR-031). Null for assets that never came from a stock-managed item.
    /// </summary>
    public int? ItemId { get; set; }

    public int? LocationId { get; set; }
    public int? EmployeeId { get; set; }

    // Independent department (D02)
    public int? DepartmentId { get; set; }

    public string? AssetTag { get; set; }
    public string? Barcode { get; set; }
    public string? SerialNumber { get; set; }

    /// <summary>
    /// عدد الوحدات التي تمثلها البطاقة (DEP-043). يدخل في احتساب تكلفة التسجيل
    /// (<c>سعر الوحدة × الكمية</c>) ولا تُدار محاسبياً لكل وحدة. يُقفل بعد التسجيل.
    /// </summary>
    public int Quantity { get; set; } = 1;

    // Lifecycle
    public AssetAssetStatus Status { get; set; } = AssetAssetStatus.Draft;

    /// <summary>Technical condition, recorded at receipt or count time.</summary>
    public AssetCondition? Condition { get; set; }

    /// <summary>Actual readiness; depreciation may not start before it (FR-041).</summary>
    public DateOnly? AvailableForUseDate { get; set; }

    public DateOnly? DepreciationStartDate { get; set; }

    /// <summary>Overrides the group default. Never set for a non-depreciable group.</summary>
    public int? UsefulLifeYears { get; set; }

    public string? Notes { get; set; }
    public bool IsActive { get; set; } = true;
    public byte[] RowVersion { get; set; } = [];

    // Navigation
    public AssetGroup? AssetGroup { get; set; }
    public Item? Item { get; set; }
    public Location? Location { get; set; }
    public Employee? Employee { get; set; }
    public OrganizationalUnit? Department { get; set; }

    /// <summary>Registered cards can be activated; the activation call supplies the readiness date.</summary>
    public bool CanActivate() =>
        Status == AssetAssetStatus.Registered;

    /// <summary>
    /// الكمية مقفلة بعد التسجيل (DEP-043): تغييرها بعد الإثبات يفسد التكلفة
    /// التاريخية، لذلك تُعدَّل فقط ما دامت البطاقة مسودة.
    /// </summary>
    public bool IsQuantityLocked() =>
        Status != AssetAssetStatus.Draft;

    public bool CanDeactivate() =>
        Status == AssetAssetStatus.Active;

    /// <summary>
    /// Activates a registered card and stamps its readiness date. The date is an
    /// input of the transition (FR-003): it is set here, never required beforehand —
    /// otherwise a fresh Draft→Registered card could never be activated.
    /// </summary>
    public void Activate(DateOnly availableForUseDate)
    {
        if (!CanActivate())
            throw new InvalidOperationException(
                $"Cannot activate asset in state {Status}. Requires Registered.");

        Status = AssetAssetStatus.Active;
        AvailableForUseDate = availableForUseDate;
    }

    public void TransitionToRegistered()
    {
        if (Status != AssetAssetStatus.Draft)
            throw new InvalidOperationException(
                $"Cannot transition to Registered from {Status}. Only Draft assets can be registered.");

        Status = AssetAssetStatus.Registered;
    }

    public void EnterMaintenance()
    {
        if (Status != AssetAssetStatus.Active)
            throw new InvalidOperationException(
                $"Cannot enter maintenance from {Status}. Only Active assets can enter maintenance.");

        Status = AssetAssetStatus.UnderMaintenance;
    }

    public void ResumeFromMaintenance()
    {
        if (Status != AssetAssetStatus.UnderMaintenance)
            throw new InvalidOperationException(
                $"Cannot resume from {Status}.");

        Status = AssetAssetStatus.Active;
    }

    /// <summary>
    /// Returns a recognised card to Draft when its registration completes its
    /// reversal. Deliberately leaves <see cref="IsActive"/> untouched: a reversal
    /// never activates or deactivates anything — a card deactivated administratively
    /// keeps that state as a Draft.
    /// </summary>
    public void ReturnToDraft()
    {
        if (Status is not (AssetAssetStatus.Active or AssetAssetStatus.Registered))
            throw new InvalidOperationException(
                $"Cannot return to Draft from {Status}. Only a recognised card can.");

        Status = AssetAssetStatus.Draft;
    }
}
