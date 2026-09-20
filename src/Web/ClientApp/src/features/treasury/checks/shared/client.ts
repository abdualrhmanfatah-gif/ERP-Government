import {
  ChecksClient,
  CheckDto,
  CheckDetailDto,
  ClearCheckCommand,
  BounceCheckCommand,
} from '@/web-api-client';
import { apiFetchFn } from '@/shared/api/http';

const client = new ChecksClient(undefined, apiFetchFn);

// BLOCKED (B1-F0.7): the backend exposes only POST /api/Checks/{id}/clear and
// /bounce (see Web/Endpoints/Revenue/Checks.cs). There is no list or detail
// endpoint and no generated client method, so these operations fail explicitly
// instead of returning fabricated empty data.
export async function getChecks(_params: {
  from: string;
  to: string;
  status?: string;
}): Promise<CheckDto[]> {
  throw new Error('قائمة الشيكات غير متوفرة: نقطة النهاية غير مطبقة في الخادم');
}

export async function getCheckById(_id: number): Promise<CheckDetailDto> {
  throw new Error('تفاصيل الشيك غير متوفرة: نقطة النهاية غير مطبقة في الخادم');
}

export async function clearCheck(
  id: number,
  data: { clearedAt: string; rowVersion: string }
): Promise<void> {
  await client.clear(id, new ClearCheckCommand({
    clearedAt: new Date(data.clearedAt),
    rowVersion: data.rowVersion,
  }));
}

export async function bounceCheck(
  id: number,
  data: { bouncedAt: string; reason?: string; rowVersion: string }
): Promise<void> {
  await client.bounce(id, new BounceCheckCommand({
    bouncedAt: new Date(data.bouncedAt),
    reason: data.reason,
    rowVersion: data.rowVersion,
  }));
}

export async function replaceCheck(
  _id: number,
  _data: {
    paymentMethod: string;
    voucherDate: string;
    checkDetails?: { bankName: string; checkNumber: string; checkDate: string; amount: number };
    rowVersion: string;
  }
): Promise<void> {
  // API has no replace endpoint — stub until endpoint is added
  throw new Error('استبدال الشيك غير مدعوم حالياً');
}

export type { CheckDto, CheckDetailDto };
