import type { OperationType } from '../../shared/status';

/**
 * One entry per operation family. Every shared surface (list, detail, lifecycle,
 * navigation) reads its labels, API base path, SPA route, and permission codes
 * from here instead of restating them per feature.
 *
 * Permission names mirror the backend constants; create/edit uses `.Prepare`
 * (not the legacy `.Create` still present in old route definitions).
 */
export interface OperationTypeConfig {
  type: OperationType;
  /** API route group, e.g. `/api/AssetReceipts`. */
  apiBase: string;
  /** SPA route root, e.g. `/assets/receipts`. */
  routeBase: string;
  listTitle: string;
  createTitle: string;
  detailTitle: string;
  createLabel: string;
  viewPermission: string;
  preparePermission: string;
  submitPermission: string;
  approvePermission: string;
  returnPermission: string;
  cancelPermission: string;
  executePermission: string;
  reversePermission: string;
  /** True when executing this type needs a request body beyond the id. */
  executeNeedsAssetGroup?: boolean;
  /** True when lifecycle completion is the count-specific complete command. */
  executeIsComplete?: boolean;
}

export const operationTypeConfigs: Record<OperationType, OperationTypeConfig> = {
  Receipt: {
    type: 'Receipt',
    apiBase: '/api/AssetReceipts',
    routeBase: '/assets/receipts',
    listTitle: 'إيصالات الاستلام',
    createTitle: 'إيصال استلام جديد',
    detailTitle: 'تفاصيل إيصال الاستلام',
    createLabel: 'إيصال استلام',
    viewPermission: 'AssetReceipts.View',
    preparePermission: 'AssetReceipts.Prepare',
    submitPermission: 'AssetReceipts.Submit',
    approvePermission: 'AssetReceipts.Approve',
    returnPermission: 'AssetReceipts.ReturnForCorrection',
    cancelPermission: 'AssetReceipts.Cancel',
    executePermission: 'AssetReceipts.Execute',
    reversePermission: 'AssetReceipts.Reverse',
    executeNeedsAssetGroup: true,
  },
  Registration: {
    type: 'Registration',
    apiBase: '/api/AssetRegistrations',
    routeBase: '/assets/registrations',
    listTitle: 'تسجيل الأصول',
    createTitle: 'تسجيل أصول جديد',
    detailTitle: 'تفاصيل تسجيل الأصل',
    createLabel: 'تسجيل أصل',
    viewPermission: 'AssetRegistrations.View',
    preparePermission: 'AssetRegistrations.Prepare',
    submitPermission: 'AssetRegistrations.Submit',
    approvePermission: 'AssetRegistrations.Approve',
    returnPermission: 'AssetRegistrations.ReturnForCorrection',
    cancelPermission: 'AssetRegistrations.Cancel',
    executePermission: 'AssetRegistrations.Execute',
    reversePermission: 'AssetRegistrations.Reverse',
  },
  Transfer: {
    type: 'Transfer',
    apiBase: '/api/AssetTransfers',
    routeBase: '/assets/transfers',
    listTitle: 'تحويل الأصول',
    createTitle: 'تحويل أصول جديد',
    detailTitle: 'تفاصيل التحويل',
    createLabel: 'تحويل أصول',
    viewPermission: 'AssetTransfers.View',
    preparePermission: 'AssetTransfers.Prepare',
    submitPermission: 'AssetTransfers.Submit',
    approvePermission: 'AssetTransfers.Approve',
    returnPermission: 'AssetTransfers.ReturnForCorrection',
    cancelPermission: 'AssetTransfers.Cancel',
    executePermission: 'AssetTransfers.Execute',
    reversePermission: 'AssetTransfers.Reverse',
  },
  Disposal: {
    type: 'Disposal',
    apiBase: '/api/AssetDisposals',
    routeBase: '/assets/disposals',
    listTitle: 'استبعاد الأصول',
    createTitle: 'استبعاد أصول جديد',
    detailTitle: 'تفاصيل الاستبعاد',
    createLabel: 'استبعاد أصول',
    viewPermission: 'AssetDisposals.View',
    preparePermission: 'AssetDisposals.Prepare',
    submitPermission: 'AssetDisposals.Submit',
    approvePermission: 'AssetDisposals.Approve',
    returnPermission: 'AssetDisposals.ReturnForCorrection',
    cancelPermission: 'AssetDisposals.Cancel',
    executePermission: 'AssetDisposals.Execute',
    reversePermission: 'AssetDisposals.Reverse',
  },
  Revaluation: {
    type: 'Revaluation',
    apiBase: '/api/AssetRevaluations',
    routeBase: '/assets/revaluations',
    listTitle: 'إعادة تقييم الأصول',
    createTitle: 'إعادة تقييم جديدة',
    detailTitle: 'تفاصيل إعادة التقييم',
    createLabel: 'إعادة تقييم',
    viewPermission: 'AssetRevaluations.View',
    preparePermission: 'AssetRevaluations.Prepare',
    submitPermission: 'AssetRevaluations.Submit',
    approvePermission: 'AssetRevaluations.Approve',
    returnPermission: 'AssetRevaluations.ReturnForCorrection',
    cancelPermission: 'AssetRevaluations.Cancel',
    executePermission: 'AssetRevaluations.Execute',
    reversePermission: 'AssetRevaluations.Reverse',
  },
  Impairment: {
    type: 'Impairment',
    apiBase: '/api/AssetImpairments',
    routeBase: '/assets/impairments',
    listTitle: 'هبوط قيمة الأصول',
    createTitle: 'هبوط قيمة جديد',
    detailTitle: 'تفاصيل هبوط القيمة',
    createLabel: 'هبوط قيمة',
    viewPermission: 'AssetImpairments.View',
    preparePermission: 'AssetImpairments.Prepare',
    submitPermission: 'AssetImpairments.Submit',
    approvePermission: 'AssetImpairments.Approve',
    returnPermission: 'AssetImpairments.ReturnForCorrection',
    cancelPermission: 'AssetImpairments.Cancel',
    executePermission: 'AssetImpairments.Execute',
    reversePermission: 'AssetImpairments.Reverse',
  },
  Depreciation: {
    type: 'Depreciation',
    apiBase: '/api/AssetDepreciation',
    routeBase: '/assets/depreciation',
    listTitle: 'الإهلاك',
    createTitle: 'تشغيل الإهلاك',
    detailTitle: 'تفاصيل تشغيل الإهلاك',
    createLabel: 'تشغيل الإهلاك',
    viewPermission: 'AssetDepreciation.View',
    preparePermission: 'AssetDepreciation.Run',
    submitPermission: 'AssetDepreciation.Submit',
    approvePermission: 'AssetDepreciation.Approve',
    returnPermission: 'AssetDepreciation.ReturnForCorrection',
    cancelPermission: 'AssetDepreciation.Cancel',
    executePermission: 'AssetDepreciation.Post',
    reversePermission: 'AssetDepreciation.Reverse',
  },
  Count: {
    type: 'Count',
    apiBase: '/api/AssetCounts',
    routeBase: '/assets/counts',
    listTitle: 'الجرد الفعلي',
    createTitle: 'جرد فعلي جديد',
    detailTitle: 'تفاصيل الجرد وخطوطه',
    createLabel: 'جرد فعلي',
    viewPermission: 'AssetCounts.View',
    preparePermission: 'AssetCounts.Prepare',
    submitPermission: 'AssetCounts.Submit',
    approvePermission: 'AssetCounts.Approve',
    returnPermission: 'AssetCounts.ReturnForCorrection',
    cancelPermission: 'AssetCounts.Cancel',
    executePermission: 'AssetCounts.Execute',
    reversePermission: 'AssetCounts.Reverse',
    executeIsComplete: true,
  },
  CostAddition: {
    type: 'CostAddition',
    apiBase: '/api/AssetCostAdditions',
    routeBase: '/assets/cost-additions',
    listTitle: 'إضافات التكلفة',
    createTitle: 'إضافة تكلفة جديدة',
    detailTitle: 'تفاصيل إضافة التكلفة',
    createLabel: 'إضافة تكلفة',
    viewPermission: 'AssetCostAdditions.View',
    preparePermission: 'AssetCostAdditions.Prepare',
    submitPermission: 'AssetCostAdditions.Submit',
    approvePermission: 'AssetCostAdditions.Approve',
    returnPermission: 'AssetCostAdditions.ReturnForCorrection',
    cancelPermission: 'AssetCostAdditions.Cancel',
    executePermission: 'AssetCostAdditions.Execute',
    reversePermission: 'AssetCostAdditions.Reverse',
  },
};

export const operationTypeList = Object.values(operationTypeConfigs);

export function configFor(type: OperationType): OperationTypeConfig {
  return operationTypeConfigs[type];
}
