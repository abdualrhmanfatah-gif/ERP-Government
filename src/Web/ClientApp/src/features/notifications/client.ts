import {
  NotificationsClient,
  type NotificationDto as GeneratedNotificationDto,
} from '../../web-api-client';
import { apiFetchFn } from '@/shared/api/http';
import type { NotificationDto, PaginatedResult, UnreadCountDto } from './types';

const client = new NotificationsClient(undefined, apiFetchFn);

function toNotificationDto(dto: GeneratedNotificationDto): NotificationDto {
  return {
    id: dto.id ?? 0,
    userId: dto.userId ?? 0,
    notificationType: dto.notificationType ?? '',
    title: dto.title ?? '',
    message: dto.message ?? '',
    documentType: dto.documentType ?? null,
    documentId: dto.documentId ?? null,
    priority: dto.priority ?? '',
    isRead: dto.isRead ?? false,
    readAt: dto.readAt ? new Date(dto.readAt).toISOString() : null,
    created: dto.created ? new Date(dto.created).toISOString() : '',
  };
}

export const notificationsClient = {
  async list(page = 1, pageSize = 25): Promise<PaginatedResult<NotificationDto>> {
    const result = await client.notificationsGET(page, pageSize);
    return {
      items: (result.items ?? []).map(toNotificationDto),
      total: result.total ?? 0,
      page: result.page ?? page,
      pageSize: result.pageSize ?? pageSize,
    };
  },

  async unreadCount(): Promise<UnreadCountDto> {
    const result = await client.unreadCount();
    return { count: result.count ?? 0 };
  },

  markAsRead: (id: number): Promise<void> => client.read(id),

  markAllAsRead: (): Promise<void> => client.readAll(),

  delete: (id: number): Promise<void> => client.notificationsDELETE(id),

  clearAll: (): Promise<void> => client.all(),
};
