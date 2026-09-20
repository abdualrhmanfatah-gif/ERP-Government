import {
  DocumentsClient,
} from '../../../web-api-client';
import { apiFetch, apiFetchFn } from '@/shared/api/http';
import { api, ApiError } from '@/shared/api';
import type {
  ApprovalRecord,
  StatusLogRecord,
  AttachmentRecord,
  AttachmentRequirement,
  AttachmentGateCheckResponse,
} from './types';

const generatedClient = new DocumentsClient(undefined, apiFetchFn);

async function throwFromResponse(response: Response): Promise<never> {
  const text = await response.text();
  let body: unknown;
  try {
    body = JSON.parse(text);
  } catch {
    body = text;
  }
  throw new ApiError(response.status, text || `HTTP ${response.status}`, body);
}

export const documentsKeys = {
  all: ['documents'] as const,
  approvals: (type: string, id: number) => [...documentsKeys.all, 'approvals', type, id] as const,
  statusLog: (type: string, id: number) => [...documentsKeys.all, 'statusLog', type, id] as const,
  attachments: (type: string, id: number) => [...documentsKeys.all, 'attachments', type, id] as const,
  requirements: (type: string) => [...documentsKeys.all, 'requirements', type] as const,
  gateCheck: (type: string, id: number) => [...documentsKeys.all, 'gateCheck', type, id] as const,
};

// Reads use the shared api wrapper: the generated DocumentsClient methods return
// void because the OpenAPI responses carry no content schema, and the upload
// method references an undeclared FileParameter (spec models the file as a
// $ref: IFormFile instead of an inline binary schema).
export const documentsClient = {
  async getApprovals(documentType: string, documentId: number): Promise<ApprovalRecord[]> {
    return api.get<ApprovalRecord[]>(`/api/Documents/${documentType}/${documentId}/approvals`);
  },

  async getStatusLog(documentType: string, documentId: number): Promise<StatusLogRecord[]> {
    return api.get<StatusLogRecord[]>(`/api/Documents/${documentType}/${documentId}/status-log`);
  },

  async getAttachments(documentType: string, documentId: number): Promise<AttachmentRecord[]> {
    return api.get<AttachmentRecord[]>(`/api/Documents/${documentType}/${documentId}/attachments`);
  },

  async getRequirements(documentType: string): Promise<AttachmentRequirement[]> {
    return api.get<AttachmentRequirement[]>(`/api/Documents/${documentType}/attachment-requirements`);
  },

  async checkGate(documentType: string, documentId: number): Promise<AttachmentGateCheckResponse> {
    return api.get<AttachmentGateCheckResponse>(`/api/Documents/${documentType}/${documentId}/attachment-gate-check`);
  },

  async upload(
    documentType: string,
    documentId: number,
    file: File,
    attachmentTypeCode?: string,
  ): Promise<number> {
    const formData = new FormData();
    formData.append('file', file);
    const query = attachmentTypeCode ? `?attachmentTypeCode=${encodeURIComponent(attachmentTypeCode)}` : '';
    // Content-Type is intentionally not set: the browser must generate the boundary.
    const response = await apiFetch(`/api/Documents/${documentType}/${documentId}/attachments${query}`, {
      method: 'POST',
      body: formData,
    });
    if (!response.ok) return throwFromResponse(response);

    // Backend contract: 201 Created with the new attachment id as a bare JSON number
    // (Results.Created(url, result.Value)). A missing/invalid id is never treated as success.
    const text = await response.text();
    if (!text) {
      throw new ApiError(response.status, 'استجابة رفع غير صالحة: معرف المرفق مفقود.', text);
    }
    let parsed: unknown;
    try {
      parsed = JSON.parse(text);
    } catch {
      throw new ApiError(response.status, 'استجابة رفع غير صالحة: معرف المرفق مفقود.', text);
    }
    if (parsed && typeof parsed === 'object' && (parsed as { succeeded?: boolean }).succeeded === false) {
      const errors = (parsed as { errors?: string[] }).errors;
      throw new ApiError(response.status, errors?.join('\n') ?? 'فشل رفع المرفق', parsed);
    }
    const id = typeof parsed === 'number'
      ? parsed
      : (parsed as { value?: number } | null)?.value;
    if (typeof id !== 'number' || !Number.isFinite(id) || id <= 0) {
      throw new ApiError(response.status, 'استجابة رفع غير صالحة: معرف المرفق مفقود.', parsed);
    }
    return id;
  },

  async deleteAttachment(id: number): Promise<void> {
    await generatedClient.attachmentsDELETE(id);
  },

  async downloadAttachment(id: number): Promise<Blob> {
    const response = await apiFetch(`/api/Documents/attachments/${id}/download`, {
      headers: { Accept: '*/*' },
    });
    if (!response.ok) return throwFromResponse(response);
    return response.blob();
  },

  async previewAttachment(id: number): Promise<Blob> {
    const response = await apiFetch(`/api/Documents/attachments/${id}/preview`, {
      headers: { Accept: '*/*' },
    });
    if (!response.ok) return throwFromResponse(response);
    return response.blob();
  },
};
