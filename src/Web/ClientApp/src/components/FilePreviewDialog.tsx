import { Download } from 'lucide-react';
import { Dialog } from '@/components/ui/Dialog';
import { Button } from '@/components/ui/Button';
import { Loading } from '@/components/ui/Loading';
import { Alert } from '@/components/ui/Alert';
import { useFileBlob } from './file-preview/useFileBlob';
import { documentsClient } from '@/features/documents/shared/client';
import { TextViewer } from './file-preview/TextViewer';
import type { AttachmentRecord } from '@/features/documents/shared/types';
import { formatFileSize } from '@/shared/utils/file-utils';

interface FilePreviewDialogProps {
  open: boolean;
  onClose: () => void;
  attachment: AttachmentRecord | null;
}

const PDF_TYPES = ['application/pdf'];
const WORD_TYPES = [
  'application/vnd.openxmlformats-officedocument.wordprocessingml.document',
  'application/msword',
];
const EXCEL_TYPES = [
  'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet',
  'application/vnd.ms-excel',
  'text/csv',
];
const TEXT_TYPES = [
  'text/plain',
  'text/html',
  'text/css',
  'text/javascript',
  'application/json',
  'application/xml',
  'text/xml',
];

function isPdf(mime: string) {
  return PDF_TYPES.includes(mime);
}
function isWord(mime: string) {
  return WORD_TYPES.includes(mime);
}
function isExcel(mime: string) {
  return EXCEL_TYPES.includes(mime);
}
function isText(mime: string) {
  return mime.startsWith('text/') || TEXT_TYPES.includes(mime);
}
function isImage(mime: string) {
  return mime.startsWith('image/');
}

export function FilePreviewDialog({ open, onClose, attachment }: FilePreviewDialogProps) {
  const { url, blob, isLoading, error } = useFileBlob(attachment?.id ?? null);

  if (!attachment) return null;

  const handleDownload = async () => {
    if (!attachment) return;
    try {
      const blob = await documentsClient.downloadAttachment(attachment.id);
      const blobUrl = URL.createObjectURL(blob);
      const a = document.createElement('a');
      a.href = blobUrl;
      a.download = attachment.fileName;
      a.click();
      URL.revokeObjectURL(blobUrl);
    } catch {
      // silent
    }
  };

  const renderContent = () => {
    if (isLoading) return <Loading />;
    if (error) return <Alert variant="error">{error}</Alert>;
    if (!url) return null;

    if (isPdf(attachment.mimeType) && url)
      return (
        <iframe
          src={url}
          title={attachment.fileName}
          className="w-full border-0 rounded"
          style={{ height: '70vh' }}
        />
      );
    if (isWord(attachment.mimeType) && url)
      return (
        <iframe
          src={url}
          title={attachment.fileName}
          className="w-full border-0 rounded"
          style={{ height: '70vh' }}
        />
      );
    if (isExcel(attachment.mimeType) && url)
      return (
        <iframe
          src={url}
          title={attachment.fileName}
          className="w-full border-0 rounded"
          style={{ height: '70vh' }}
        />
      );
    if (isText(attachment.mimeType) && blob) return <TextViewer blob={blob} />;
    if (isImage(attachment.mimeType))
      return (
        <div className="flex justify-center overflow-auto max-h-[70vh]">
          <img src={url} alt={attachment.fileName} className="max-w-full object-contain" />
        </div>
      );

    return (
      <div className="text-center py-8">
        <p className="text-[var(--color-on-surface-variant)] mb-4">
          لا يمكن استعراض هذا النوع من الملفات
        </p>
        <Button variant="outline" onClick={handleDownload}>
          <Download size={16} className="ml-2" />
          تحميل الملف
        </Button>
      </div>
    );
  };

  return (
    <Dialog
      open={open}
      onClose={onClose}
      title={attachment.fileName}
      className="w-[92vw] max-w-none"
      footer={
        <div className="flex gap-2">
          <Button variant="outline" onClick={handleDownload} disabled={!url}>
            <Download size={16} className="ml-2" />
            تحميل
          </Button>
          <Button variant="ghost" onClick={onClose}>
            إغلاق
          </Button>
        </div>
      }
    >
      <div className="text-xs text-[var(--color-on-surface-variant)] mb-3">
        {formatFileSize(attachment.sizeBytes)}
      </div>
      {renderContent()}
    </Dialog>
  );
}
