import { useState, useCallback, useRef } from 'react';
import { useNavigate } from 'react-router-dom';
import { AccountingJournalEntryForm } from '@/components/AccountingJournalEntryForm';
import { FileUploadZone } from '@/components/FileUploadZone';
import { documentsClient } from '@/features/documents/shared/client';
import { notify } from '@/features/notifications/notify';
import { Button, Page } from '@/components/ui';

export function JournalEntryCreatePage() {
  const navigate = useNavigate();
  const [formState, setFormState] = useState({ canSave: false, isSaving: false });
  const [isUploadingPending, setIsUploadingPending] = useState(false);
  const pendingFiles = useRef<File[]>([]);

  const handleUpload = useCallback(async (file: File) => {
    pendingFiles.current.push(file);
    notify({ type: 'info', title: 'سيتم رفع الملف بعد إنشاء القيد' });
  }, []);

  const handleSuccess = useCallback(async (id: number) => {
    if (pendingFiles.current.length > 0) {
      setIsUploadingPending(true);
      for (const file of pendingFiles.current) {
        try {
          await documentsClient.upload('JournalEntry', id, file);
          notify({ type: 'success', title: `تم رفع ${file.name}` });
        } catch {
          notify({ type: 'error', title: `فشل رفع ${file.name}` });
        }
      }
      pendingFiles.current = [];
      setIsUploadingPending(false);
    }
    navigate(`/accounting/journal-entries/${id}`);
  }, [navigate]);

  return (
    <Page
      title="إنشاء قيد يومية"
      description="أدخل بيانات القيد ثم أضف البيان"
      actions={
        <>
          <Button
            type="submit"
            form="journal-entry-form"
            variant="primary"
            disabled={!formState.canSave || formState.isSaving}
            loading={formState.isSaving}
          >
            حفظ القيد
          </Button>
          <Button
            variant="ghost"
            onClick={() => navigate('/accounting/journal-entries')}
            disabled={formState.isSaving}
          >
            إلغاء
          </Button>
        </>
      }
    >
      <div className="grid grid-cols-1 lg:grid-cols-12 gap-6">
        {/* العمود الرئيسي: النموذج */}
        <div className="lg:col-span-8">
          <AccountingJournalEntryForm
            mode="create"
            onSuccess={handleSuccess}
            onStateChange={setFormState}
          />
        </div>

        {/* العمود الجانبي: المرفقات */}
        <div className="lg:col-span-4 space-y-6">
          <div className="space-y-3">
            <p className="text-sm font-semibold text-[var(--color-on-surface)]">المرفقات</p>
            <FileUploadZone onUpload={handleUpload} isUploading={isUploadingPending} />
            <p className="text-xs text-[var(--color-on-surface-variant)]">سيتم رفع الملفات المضافة بعد حفظ القيد.</p>
          </div>
        </div>
      </div>
    </Page>
  );
}
