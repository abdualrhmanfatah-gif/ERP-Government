import type { CheckDto, CheckDetailDto } from '@/web-api-client';
import { api } from '@/shared/api';

const base = '/api/Revenue/Checks';

export async function getChecks(params: {
    from: string;
    to: string;
    status?: string;
}): Promise<CheckDto[]> {
    const query = new URLSearchParams({ From: params.from, To: params.to });
    if (params.status) query.append('Status', params.status);
    return await api.get<CheckDto[]>(`${base}?${query.toString()}`);
}

export async function getCheckById(id: number): Promise<CheckDetailDto> {
    return await api.get<CheckDetailDto>(`${base}/${id}`);
}

export async function clearCheck(
    id: number,
    data: { clearedAt: string; rowVersion: string }
): Promise<void> {
    await api.post(`${base}/${id}/clear`, {
        id,
        clearedAt: data.clearedAt,
        rowVersion: data.rowVersion,
    });
}

export async function bounceCheck(
    id: number,
    data: { bouncedAt: string; reason?: string; rowVersion: string }
): Promise<void> {
    await api.post(`${base}/${id}/bounce`, {
        id,
        bouncedAt: data.bouncedAt,
        reason: data.reason,
        rowVersion: data.rowVersion,
    });
}

export async function replaceCheck(
    id: number,
    data: {
        paymentMethod: string;
        voucherDate: string;
        checkDetails?: { bankName: string; checkNumber: string; checkDate: string; amount: number };
        rowVersion: string;
    }
): Promise<void> {
    await api.post(`${base}/${id}/replace`, {
        checkId: id,
        paymentMethod: data.paymentMethod,
        voucherDate: data.voucherDate,
        checkDetails: data.checkDetails,
        rowVersion: data.rowVersion,
    });
}

export type { CheckDto, CheckDetailDto };
