import { z } from 'zod';

export const createDisbursementRequestSchema = z.object({
  beneficiaryName: z.string().trim().min(1, 'اسم المستفيد مطلوب').max(200),
  beneficiaryPartyId: z.number().positive().optional().nullable(),
  requestedAmount: z.number().positive('المبلغ المطلوب يجب أن يكون أكبر من صفر').max(9999999999999.99, 'المبلغ يتجاوز الحد الأقصى'),
  currencyId: z.number().positive('العملة مطلوبة'),
  purpose: z.string().trim().min(1, 'الغرض مطلوب').max(500),
  financialYearId: z.number().positive('السنة المالية مطلوبة'),
  notes: z.string().optional(),
});

export type CreateDisbursementRequestFormData = z.infer<typeof createDisbursementRequestSchema>;
