using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Enums;

namespace ERP_Government.Application.Assets.Operations.Common;

/// <summary>
/// Resolves the per-type permission code for each lifecycle action (FR-111, FR-112).
/// </summary>
/// <remarks>
/// Every operation type has the same seven mutating actions plus its own read
/// permission, so the shared lifecycle commands cannot hard-code a single policy:
/// the policy depends on the operation's own type. The mapping is declared once here
/// so the nine types cannot drift apart, and an unmapped type throws instead of
/// silently defaulting to a broader permission.
/// </remarks>
public static class AssetOperationPermissions
{
    private static readonly IReadOnlyDictionary<(AssetOperationType OperationType, AssetOperationAction Action), string> s_codes =
        new Dictionary<(AssetOperationType, AssetOperationAction), string>
        {
            [(AssetOperationType.Receipt, AssetOperationAction.Submit)] = PermissionCodes.AssetReceiptsSubmit,
            [(AssetOperationType.Receipt, AssetOperationAction.Approve)] = PermissionCodes.AssetReceiptsApprove,
            [(AssetOperationType.Receipt, AssetOperationAction.ReturnForCorrection)] = PermissionCodes.AssetReceiptsReturnForCorrection,
            [(AssetOperationType.Receipt, AssetOperationAction.Execute)] = PermissionCodes.AssetReceiptsExecute,
            [(AssetOperationType.Receipt, AssetOperationAction.Cancel)] = PermissionCodes.AssetReceiptsCancel,
            [(AssetOperationType.Receipt, AssetOperationAction.Reverse)] = PermissionCodes.AssetReceiptsReverse,
            [(AssetOperationType.Receipt, AssetOperationAction.View)] = PermissionCodes.AssetReceiptsView,

            [(AssetOperationType.Registration, AssetOperationAction.Submit)] = PermissionCodes.AssetRegistrationsSubmit,
            [(AssetOperationType.Registration, AssetOperationAction.Approve)] = PermissionCodes.AssetRegistrationsApprove,
            [(AssetOperationType.Registration, AssetOperationAction.ReturnForCorrection)] = PermissionCodes.AssetRegistrationsReturnForCorrection,
            [(AssetOperationType.Registration, AssetOperationAction.Execute)] = PermissionCodes.AssetRegistrationsExecute,
            [(AssetOperationType.Registration, AssetOperationAction.Cancel)] = PermissionCodes.AssetRegistrationsCancel,
            [(AssetOperationType.Registration, AssetOperationAction.Reverse)] = PermissionCodes.AssetRegistrationsReverse,
            [(AssetOperationType.Registration, AssetOperationAction.View)] = PermissionCodes.AssetRegistrationsView,

            [(AssetOperationType.Transfer, AssetOperationAction.Submit)] = PermissionCodes.AssetTransfersSubmit,
            [(AssetOperationType.Transfer, AssetOperationAction.Approve)] = PermissionCodes.AssetTransfersApprove,
            [(AssetOperationType.Transfer, AssetOperationAction.ReturnForCorrection)] = PermissionCodes.AssetTransfersReturnForCorrection,
            [(AssetOperationType.Transfer, AssetOperationAction.Execute)] = PermissionCodes.AssetTransfersExecute,
            [(AssetOperationType.Transfer, AssetOperationAction.Cancel)] = PermissionCodes.AssetTransfersCancel,
            [(AssetOperationType.Transfer, AssetOperationAction.Reverse)] = PermissionCodes.AssetTransfersReverse,
            [(AssetOperationType.Transfer, AssetOperationAction.View)] = PermissionCodes.AssetTransfersView,

            [(AssetOperationType.Disposal, AssetOperationAction.Submit)] = PermissionCodes.AssetDisposalsSubmit,
            [(AssetOperationType.Disposal, AssetOperationAction.Approve)] = PermissionCodes.AssetDisposalsApprove,
            [(AssetOperationType.Disposal, AssetOperationAction.ReturnForCorrection)] = PermissionCodes.AssetDisposalsReturnForCorrection,
            [(AssetOperationType.Disposal, AssetOperationAction.Execute)] = PermissionCodes.AssetDisposalsExecute,
            [(AssetOperationType.Disposal, AssetOperationAction.Cancel)] = PermissionCodes.AssetDisposalsCancel,
            [(AssetOperationType.Disposal, AssetOperationAction.Reverse)] = PermissionCodes.AssetDisposalsReverse,
            [(AssetOperationType.Disposal, AssetOperationAction.View)] = PermissionCodes.AssetDisposalsView,

            [(AssetOperationType.Revaluation, AssetOperationAction.Submit)] = PermissionCodes.AssetRevaluationsSubmit,
            [(AssetOperationType.Revaluation, AssetOperationAction.Approve)] = PermissionCodes.AssetRevaluationsApprove,
            [(AssetOperationType.Revaluation, AssetOperationAction.ReturnForCorrection)] = PermissionCodes.AssetRevaluationsReturnForCorrection,
            [(AssetOperationType.Revaluation, AssetOperationAction.Execute)] = PermissionCodes.AssetRevaluationsExecute,
            [(AssetOperationType.Revaluation, AssetOperationAction.Cancel)] = PermissionCodes.AssetRevaluationsCancel,
            [(AssetOperationType.Revaluation, AssetOperationAction.Reverse)] = PermissionCodes.AssetRevaluationsReverse,
            [(AssetOperationType.Revaluation, AssetOperationAction.View)] = PermissionCodes.AssetRevaluationsView,

            [(AssetOperationType.Impairment, AssetOperationAction.Submit)] = PermissionCodes.AssetImpairmentsSubmit,
            [(AssetOperationType.Impairment, AssetOperationAction.Approve)] = PermissionCodes.AssetImpairmentsApprove,
            [(AssetOperationType.Impairment, AssetOperationAction.ReturnForCorrection)] = PermissionCodes.AssetImpairmentsReturnForCorrection,
            [(AssetOperationType.Impairment, AssetOperationAction.Execute)] = PermissionCodes.AssetImpairmentsExecute,
            [(AssetOperationType.Impairment, AssetOperationAction.Cancel)] = PermissionCodes.AssetImpairmentsCancel,
            [(AssetOperationType.Impairment, AssetOperationAction.Reverse)] = PermissionCodes.AssetImpairmentsReverse,
            [(AssetOperationType.Impairment, AssetOperationAction.View)] = PermissionCodes.AssetImpairmentsView,

            [(AssetOperationType.Depreciation, AssetOperationAction.Submit)] = PermissionCodes.AssetDepreciationSubmit,
            [(AssetOperationType.Depreciation, AssetOperationAction.Approve)] = PermissionCodes.AssetDepreciationApprove,
            [(AssetOperationType.Depreciation, AssetOperationAction.ReturnForCorrection)] = PermissionCodes.AssetDepreciationReturnForCorrection,
            [(AssetOperationType.Depreciation, AssetOperationAction.Execute)] = PermissionCodes.AssetDepreciationExecute,
            [(AssetOperationType.Depreciation, AssetOperationAction.Cancel)] = PermissionCodes.AssetDepreciationCancel,
            [(AssetOperationType.Depreciation, AssetOperationAction.Reverse)] = PermissionCodes.AssetDepreciationReverse,
            [(AssetOperationType.Depreciation, AssetOperationAction.View)] = PermissionCodes.AssetDepreciationView,

            [(AssetOperationType.Count, AssetOperationAction.Submit)] = PermissionCodes.AssetCountsSubmit,
            [(AssetOperationType.Count, AssetOperationAction.Approve)] = PermissionCodes.AssetCountsApprove,
            [(AssetOperationType.Count, AssetOperationAction.ReturnForCorrection)] = PermissionCodes.AssetCountsReturnForCorrection,
            [(AssetOperationType.Count, AssetOperationAction.Execute)] = PermissionCodes.AssetCountsExecute,
            [(AssetOperationType.Count, AssetOperationAction.Cancel)] = PermissionCodes.AssetCountsCancel,
            [(AssetOperationType.Count, AssetOperationAction.Reverse)] = PermissionCodes.AssetCountsReverse,
            [(AssetOperationType.Count, AssetOperationAction.View)] = PermissionCodes.AssetCountsView,

            [(AssetOperationType.CostAddition, AssetOperationAction.Submit)] = PermissionCodes.AssetCostAdditionsSubmit,
            [(AssetOperationType.CostAddition, AssetOperationAction.Approve)] = PermissionCodes.AssetCostAdditionsApprove,
            [(AssetOperationType.CostAddition, AssetOperationAction.ReturnForCorrection)] = PermissionCodes.AssetCostAdditionsReturnForCorrection,
            [(AssetOperationType.CostAddition, AssetOperationAction.Execute)] = PermissionCodes.AssetCostAdditionsExecute,
            [(AssetOperationType.CostAddition, AssetOperationAction.Cancel)] = PermissionCodes.AssetCostAdditionsCancel,
            [(AssetOperationType.CostAddition, AssetOperationAction.Reverse)] = PermissionCodes.AssetCostAdditionsReverse,
            [(AssetOperationType.CostAddition, AssetOperationAction.View)] = PermissionCodes.AssetCostAdditionsView,
        };

    /// <summary>
    /// The permission an operation of this type needs for this action. Throws for an
    /// undeclared pair rather than falling back to a wider permission.
    /// </summary>
    public static string For(AssetOperationType operationType, AssetOperationAction action)
    {
        if (s_codes.TryGetValue((operationType, action), out var code))
            return code;

        throw new InvalidOperationException(
            $"No permission code declared for asset operation type {operationType} and action {action}.");
    }

    public static bool TryGet(AssetOperationType operationType, AssetOperationAction action, out string code) =>
        s_codes.TryGetValue((operationType, action), out code!);
}

/// <summary>The seven mutating lifecycle actions plus the per-type read permission.</summary>
public enum AssetOperationAction
{
    Submit,
    Approve,
    ReturnForCorrection,
    Execute,
    Cancel,
    Reverse,
    View
}