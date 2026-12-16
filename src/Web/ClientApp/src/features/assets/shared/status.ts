import type { BadgeVariant } from '@/components/ui/StatusBadge';
import { getActiveStatusLabel } from '@/shared/constants/labels';
import { assetStatusLabels, type AssetStatus } from '../assets/shared/types';

/**
 * Canonical asset-operation presentation maps.
 *
 * Source of truth: specs/066-asset-operations-api-ui/contracts/ui.md §4.
 * Document status and processing state are separate badge channels: a document can be
 * Approved while its posting is Pending or NeedsIntervention, so the two are never merged.
 * Every operation feature imports from this module instead of keeping local copies.
 */

export type DocumentStatus = 'Draft' | 'Submitted' | 'Approved' | 'Completed' | 'Cancelled' | 'Reversed';

export type ProcessingState = 'Idle' | 'Pending' | 'NeedsIntervention' | 'Complete';

export type OperationType =
  | 'Receipt'
  | 'Registration'
  | 'Transfer'
  | 'Disposal'
  | 'Revaluation'
  | 'Impairment'
  | 'Depreciation'
  | 'Count'
  | 'CostAddition';

export interface StatusPresentation {
  variant: BadgeVariant;
  label: string;
}

export function getActiveBadge(isActive: boolean): StatusPresentation {
  return {
    variant: isActive ? 'active' : 'inactive',
    label: getActiveStatusLabel(isActive),
  };
}

const ASSET_STATUS_PRESENTATION: Record<AssetStatus, StatusPresentation> = {
  Draft: { variant: 'draft', label: assetStatusLabels.Draft },
  Active: { variant: 'active', label: assetStatusLabels.Active },
  UnderMaintenance: { variant: 'inactive', label: assetStatusLabels.UnderMaintenance },
};

export function getAssetRecognitionBadge(status: string | null | undefined): StatusPresentation {
  if (status === 'Draft') {
    return { variant: 'draft', label: 'غير معترف به محاسبيًا' };
  }
  return { variant: 'approved', label: 'معترف به محاسبيًا' };
}

export function getAssetStatusBadge(status: string | null | undefined): StatusPresentation {
  if (status && Object.prototype.hasOwnProperty.call(ASSET_STATUS_PRESENTATION, status)) {
    return ASSET_STATUS_PRESENTATION[status as AssetStatus];
  }
  return { variant: 'draft', label: status ?? '—' };
}

const DOCUMENT_STATUS_PRESENTATION: Record<DocumentStatus, StatusPresentation> = {
  Draft: { variant: 'draft', label: 'مسودة' },
  Submitted: { variant: 'pending', label: 'مقدّم للمراجعة' },
  Approved: { variant: 'approved', label: 'معتمد' },
  Completed: { variant: 'closed', label: 'مكتمل' },
  Cancelled: { variant: 'closed', label: 'ملغى' },
  Reversed: { variant: 'closed', label: 'معكوس' },
};

const PROCESSING_STATE_PRESENTATION: Record<ProcessingState, StatusPresentation> = {
  Idle: { variant: 'inactive', label: 'لا يوجد ترحيل' },
  Pending: { variant: 'pending', label: 'بانتظار الترحيل' },
  NeedsIntervention: { variant: 'closed', label: 'فشل الترحيل — يحتاج تدخلاً' },
  Complete: { variant: 'approved', label: 'تم الترحيل' },
};

export const operationTypeLabels: Record<OperationType, string> = {
  Receipt: 'إيصال استلام',
  Registration: 'تسجيل أصل',
  Transfer: 'تحويل',
  Disposal: 'استبعاد',
  Revaluation: 'إعادة تقييم',
  Impairment: 'هبوط قيمة',
  Depreciation: 'إهلاك',
  Count: 'جرد فعلي',
  CostAddition: 'إضافة تكلفة',
};

export const processingStageLabels: Record<string, string> = {
  PostingRequest: 'طلب الترحيل',
  JournalConfirmation: 'تأكيد القيد',
};

export const processingEffectLabels: Record<string, string> = {
  Recognition: 'إثبات',
  Depreciation: 'إهلاك',
  Disposal: 'استبعاد',
  Revaluation: 'إعادة تقييم',
  Impairment: 'هبوط قيمة',
  CostAddition: 'إضافة تكلفة',
  Reversal: 'عكس',
};

function presentationFor(
  map: Record<string, StatusPresentation>,
  value: string | null | undefined,
  fallback: BadgeVariant,
): StatusPresentation {
  if (value && Object.prototype.hasOwnProperty.call(map, value)) {
    return map[value];
  }
  // Unknown values degrade to the closest base role with the raw label — never unstyled.
  return { variant: fallback, label: value ?? '—' };
}

/** Document lifecycle badge (never the processing badge). */
export function getDocumentStatusBadge(status: string | null | undefined): StatusPresentation {
  return presentationFor(DOCUMENT_STATUS_PRESENTATION, status, 'draft');
}

/** Posting/processing badge, shown alongside the document badge. */
export function getProcessingStateBadge(state: string | null | undefined): StatusPresentation {
  return presentationFor(PROCESSING_STATE_PRESENTATION, state, 'inactive');
}

export function getOperationTypeLabel(type: string | null | undefined): string {
  if (type && Object.prototype.hasOwnProperty.call(operationTypeLabels, type)) {
    return operationTypeLabels[type as OperationType];
  }
  return type ?? '—';
}

export function getProcessingStageLabel(stage: string | null | undefined): string {
  if (stage && Object.prototype.hasOwnProperty.call(processingStageLabels, stage)) {
    return processingStageLabels[stage];
  }
  return stage ?? '—';
}

export function getProcessingEffectLabel(effect: string | null | undefined): string {
  if (effect && Object.prototype.hasOwnProperty.call(processingEffectLabels, effect)) {
    return processingEffectLabels[effect];
  }
  return effect ?? '—';
}

/** Count review is metadata, not a lifecycle status. */
export function getCountReviewLabel(reviewedAt: string | null | undefined): string {
  return reviewedAt ? 'تمت المراجعة' : 'لم تتم المراجعة';
}

export const documentStatusLabels: Record<DocumentStatus, string> = Object.fromEntries(
  Object.entries(DOCUMENT_STATUS_PRESENTATION).map(([status, presentation]) => [status, presentation.label]),
) as Record<DocumentStatus, string>;

export const processingStateLabels: Record<ProcessingState, string> = Object.fromEntries(
  Object.entries(PROCESSING_STATE_PRESENTATION).map(([state, presentation]) => [state, presentation.label]),
) as Record<ProcessingState, string>;
