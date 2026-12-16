export type AssetStatus = 'Draft' | 'Active' | 'UnderMaintenance';

export type AcquisitionType = 'Purchase' | 'Grant' | 'Transfer' | 'Donation' | 'Inherited' | 'SelfConstructed';

export interface Asset {
  id: number;
  code: string;
  name: string;
  assetGroupId: number;
  assetGroupName?: string;
  status: string;
  locationName?: string;
  locationId?: number;
  employeeName?: string;
  employeeId?: number;
  currentDepartmentId?: number;
  currentDepartment?: string;
  condition?: string;
  availableForUseDate?: string;
  usefulLifeYears?: number;
  assetTag?: string;
  barcode?: string;
  serialNumber?: string;
  isActive: boolean;
  /** DEP-043: عدد الوحدات المشمولة في البطاقة؛ مقفل بعد التسجيل. */
  quantity: number;
  rowVersion: string;
}

export interface AssetAttributeValue {
  assetAttributeDefinitionId: number;
  code: string;
  name: string;
  dataType: 'Text' | 'Integer' | 'Decimal' | 'Date' | 'Boolean';
  isActive: boolean;
  textValue?: string;
  integerValue?: number;
  decimalValue?: number;
  dateValue?: string;
  booleanValue?: boolean;
}

export interface AssetAttributeValueInput {
  assetAttributeDefinitionId: number;
  textValue?: string;
  integerValue?: number;
  decimalValue?: number;
  dateValue?: string;
  booleanValue?: boolean;
}

export interface AssetValuation {
  hasRecognizedSource: boolean;
  registrationSource?: string | null;
  initialRecognitionDate?: string | null;
  baseCurrencyId?: number | null;
  grossRegistrationAmount: number;
  /** DEP-043: صافي إضافات التكلفة، بند مستقل عن إجمالي تكلفة الإثبات. */
  netCostAddition: number;
  netRevaluation: number;
  accumulatedDepreciation: number;
  accumulatedImpairment: number;
  currentValue: number;
  lastDepreciationDate?: string | null;
  isFullyDepreciated: boolean;
  hasPendingPosting: boolean;
}

export interface AssetDetail extends Asset {
  description?: string;
  locationId?: number;
  employeeId?: number;
  employeeName?: string;
  barcode?: string;
  serialNumber?: string;
  depreciationStartDate?: string;
  activationDate?: string;
  notes?: string;
  valuation?: AssetValuation;
  created: string;
  createdBy?: string;
  lastModified: string;
  lastModifiedBy?: string;
  attributeValues: AssetAttributeValue[];
}

export const assetStatusLabels: Record<AssetStatus, string> = {
  Draft: 'مسودة',
  Active: 'نشط',
  UnderMaintenance: 'تحت الصيانة',
};

export const acquisitionTypeLabels: Record<AcquisitionType, string> = {
  Purchase: 'شراء',
  Grant: 'منحة',
  Transfer: 'تحويل',
  Donation: 'هدية',
  Inherited: 'إفتتاحي',
  SelfConstructed: 'إنشاء ذاتي',
};

export const assetStatusOptions = Object.entries(assetStatusLabels).map(([value, label]) => ({ value, label }));
