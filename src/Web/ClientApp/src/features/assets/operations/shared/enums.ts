/**
 * Arabic labels and select options for the asset-operation enum families.
 * Every list/detail/form imports these instead of restating strings.
 */

export type EnumLabels = Record<string, string>;

export const receiptSourceLabels: EnumLabels = {
  InventoryIssue: 'صرف من المخزون',
  DirectAcquisition: 'اقتناء مباشر',
};

export const registrationSourceLabels: EnumLabels = {
  Receipt: 'إيصال استلام',
  OpeningBalance: 'رصيد افتتاحي',
  Count: 'جرد فعلي',
  Direct: 'تسجيل مباشر',
};

export const registrationSourceSelectionLabels: EnumLabels = Object.fromEntries(
  Object.entries(registrationSourceLabels).filter(([value]) => value !== 'Count'),
);

export const acquisitionTypeLabels: EnumLabels = {
  Purchase: 'شراء',
  Grant: 'منحة',
  Transfer: 'تحويل',
  Donation: 'تبرع',
  Inherited: 'إفتتاحي',
  SelfConstructed: 'إنشاء ذاتي',
};

export const disposalMethodLabels: EnumLabels = {
  Sale: 'بيع',
  WriteOff: 'شطب',
  Loss: 'فقد',
  Donation: 'تبرع',
};

export const measurementBasisLabels: EnumLabels = {
  FairValue: 'القيمة العادلة',
  ReplacementCost: 'تكلفة الاستبدال',
  RecoverableAmount: 'المبلغ القابل للاسترداد',
  RealisableValue: 'القيمة المتحققة',
};

export const accumulatedTreatmentLabels: EnumLabels = {
  RestateGross: 'إعادة بيان الإجمالي',
  RestateNet: 'إعادة بيان الصافي',
  TransferAccumulated: 'نقل المجمعات',
};

export const impairmentActionLabels: EnumLabels = {
  Recognise: 'إثبات هبوط',
  Recover: 'استرداد هبوط',
};

export const assessmentBasisLabels: EnumLabels = {
  ValueInUse: 'قيمة الاستخدام',
  FairValueLessCosts: 'القيمة العادلة ناقص التكاليف',
  MarketApproach: 'أسلوب السوق',
};

export const countTypeLabels: EnumLabels = {
  Comprehensive: 'جرد شامل',
  Partial: 'جرد جزئي',
};

export const foundStateLabels: EnumLabels = {
  NotExamined: 'غير مفحوص',
  Found: 'موجود',
  NotFound: 'غير موجود',
  Unverifiable: 'غير قابل للتحقق',
};

export const missedPeriodsPolicyLabels: EnumLabels = {
  CurrentPeriodOnly: 'الفترة الحالية فقط',
  CatchUp: 'احتساب الفترات الفائتة',
};

export const conditionLabels: EnumLabels = {
  Serviceable: 'صالح للخدمة',
  NeedsRepair: 'يحتاج إصلاحاً',
  OutOfService: 'خارج الخدمة',
  Defective: 'تالف',
};

export const inspectionStatusLabels: EnumLabels = {
  PendingInspection: 'بانتظار الفحص',
  Accepted: 'مقبول',
  Rejected: 'مرفوض',
};

export const depreciationMethodLabels: EnumLabels = {
  StraightLine: 'القسط الثابت',
  DecliningBalance: 'القسط المتناقص',
  UnitsOfProduction: 'وحدات الإنتاج',
};

export const prorationConventionLabels: EnumLabels = {
  None: 'بدون توزيع',
  Daily: 'يومي',
  Monthly: 'شهري',
  Yearly: 'سنوي',
};

export const journalLinkPurposeLabels: EnumLabels = {
  ProducedEntry: 'قيد ناتج',
  Allocation: 'تخصيص',
};

export const journalEntryTypeLabels: EnumLabels = {
  Recognition: 'إثبات',
  Depreciation: 'إهلاك',
  Disposal: 'استبعاد',
  Revaluation: 'إعادة تقييم',
  Impairment: 'هبوط قيمة',
  CostAddition: 'إضافة تكلفة',
  Reversal: 'عكس',
};

export const allocationRoleLabels: EnumLabels = {
  AssetGross: 'إجمالي الأصل',
  AccumulatedDepreciation: 'مجمع الإهلاك',
  AccumulatedImpairment: 'مجمع الهبوط',
};

export const entryStatusLabels: EnumLabels = {
  Draft: 'مسودة',
  Submitted: 'مقدّم',
  Approved: 'معتمد',
  Posted: 'مرحل',
  Reversed: 'معكوس',
  Cancelled: 'ملغى',
};

export const approvalActionLabels: EnumLabels = {
  Submit: 'تقديم',
  Approve: 'اعتماد',
  Return: 'إرجاع للتصحيح',
  ReturnForCorrection: 'إرجاع للتصحيح',
  Cancel: 'إلغاء',
  Reverse: 'عكس',
  Execute: 'تنفيذ',
};

export function labelFor(labels: EnumLabels, value: string | null | undefined): string {
  if (!value) return '—';
  return labels[value] ?? value;
}

export function optionsFor(labels: EnumLabels): { value: string; label: string }[] {
  return Object.entries(labels).map(([value, label]) => ({ value, label }));
}

/** Options for an optional filter, with `الكل` as the empty value. */
export function filterOptionsFor(labels: EnumLabels): { value: string; label: string }[] {
  return optionsFor(labels);
}

export function yesNoLabel(value: boolean | null | undefined): string {
  if (value === true) return 'مطابق';
  if (value === false) return 'غير مطابق';
  return '—';
}
