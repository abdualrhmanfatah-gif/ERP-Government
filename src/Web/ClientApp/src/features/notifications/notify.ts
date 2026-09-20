import { notify as toastNotify } from '@/components/ui/Toast';
import type { NotificationType } from './types';

export interface NotifyOptions {
  type?: NotificationType;
  title: string;
  message?: string;
}

export function notify({ type = 'info', title, message }: NotifyOptions) {
  toastNotify({ type, title, message });
}
