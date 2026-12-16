import { z } from 'zod';

export const createAssetSchema = z.object({
  name: z.string().min(1, 'اسم الأصل مطلوب').max(200, 'اسم الأصل يجب أن لا يتجاوز 200 حرف'),
  description: z.string().max(500, 'الوصف يجب أن لا يتجاوز 500 حرف').optional(),
  assetGroupId: z.number({ required_error: 'المجموعة مطلوبة', invalid_type_error: 'المجموعة مطلوبة' }).min(1, 'المجموعة مطلوبة'),
  locationId: z.number().optional(),
  employeeId: z.number().optional(),
  assetTag: z.string().max(50).optional(),
  barcode: z.string().max(100).optional(),
  serialNumber: z.string().max(100).optional(),
  notes: z.string().max(2000).optional(),
  condition: z.enum(['Serviceable', 'NeedsRepair', 'OutOfService', 'Defective']).optional(),
  availableForUseDate: z.string().optional(),
  usefulLifeYears: z.number().int().min(1, 'العمر الإنتاجي يجب أن يكون أكبر من صفر').optional(),
  quantity: z.coerce.number().int().min(1, 'الكمية يجب أن تكون 1 على الأقل'),
});

export const updateAssetSchema = createAssetSchema.extend({
  rowVersion: z.string().min(1, 'إصدار السطر مطلوب'),
});

export type UpdateAssetInput = z.infer<typeof updateAssetSchema>;
