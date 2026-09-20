import { useState, useEffect, useRef } from 'react';
import { documentsClient } from '@/features/documents/shared/client';

interface FileBlobState {
  blob: Blob | null;
  url: string | null;
  isLoading: boolean;
  error: string | null;
}

export function useFileBlob(attachmentId: number | null) {
  const [state, setState] = useState<FileBlobState>({
    blob: null,
    url: null,
    isLoading: false,
    error: null,
  });
  const blobUrlRef = useRef<string | null>(null);

  useEffect(() => {
    if (!attachmentId) return;

    let cancelled = false;

    const load = async () => {
      setState((s) => ({ ...s, isLoading: true, error: null }));
      try {
        const b = await documentsClient.previewAttachment(attachmentId);
        if (cancelled) return;
        if (blobUrlRef.current) URL.revokeObjectURL(blobUrlRef.current);
        const objectUrl = URL.createObjectURL(b);
        blobUrlRef.current = objectUrl;
        setState({ blob: b, url: objectUrl, isLoading: false, error: null });
      } catch (e: unknown) {
        if (cancelled) return;
        setState({
          blob: null,
          url: null,
          isLoading: false,
          error: e instanceof Error ? e.message : 'فشل تحميل الملف',
        });
      }
    };

    load();

    return () => {
      cancelled = true;
      if (blobUrlRef.current) {
        URL.revokeObjectURL(blobUrlRef.current);
        blobUrlRef.current = null;
      }
    };
  }, [attachmentId]);

  return state;
}
