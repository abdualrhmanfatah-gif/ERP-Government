import { useState, type ReactNode } from 'react';
import { useNavigate, useParams } from 'react-router-dom';
import { ArrowLeft, ExternalLink } from 'lucide-react';
import { Button, Card, Page, Tabs } from '@/components/ui';
import { getQueryErrorMessage } from '@/shared/api/query-error';
import { formatDate, formatDateTime } from '@/shared/utils/formatters';
import { getOperationTypeLabel } from '../../shared/status';
import { configFor } from '../shared/config';
import { useOperationDetail } from '../hooks/useOperations';
import { FailedProcessingBanner, HistoryPanel, JournalLinksPanel, ProcessingPanel } from '../components/OperationPanels';
import { OperationStatusPair } from '../components/OperationStatusBadges';

export function OperationDetailPage() {
  const { id } = useParams<{ id: string }>();
  const assetOperationId = Number(id);
  const navigate = useNavigate();
  const [tab, setTab] = useState('lines');
  const { data, isLoading, error, refetch } = useOperationDetail(assetOperationId);

  if (isLoading && !data) {
    return <Page title="تفاصيل العملية" loading />;
  }

  if (error || !data) {
    return (
      <Page
        title="تفاصيل العملية"
        onBack={() => navigate('/assets/operations')}
        error={error ? getQueryErrorMessage(error) : 'العملية غير موجودة أو تم حذفها'}
        onRetry={() => refetch()}
      >
        <span />
      </Page>
    );
  }

  const config = configFor(data.operationType);
  const processingState = data.processing?.state;

  return (
    <Page
      title={`عملية ${data.operationNumber}`}
      description={`${getOperationTypeLabel(data.operationType)} — ${formatDate(data.operationDate)}`}
      maxWidth="xl"
      onBack={() => navigate('/assets/operations')}
      actions={
        <Button
          variant="outline"
          size="sm"
          icon={<ExternalLink size={16} />}
          onClick={() => navigate(`${config.routeBase}/${data.assetOperationId}`)}
        >
          فتح تفاصيل {config.listTitle}
        </Button>
      }
    >
      <div className="flex flex-col gap-4">
        <FailedProcessingBanner processing={data.processing} onClick={() => setTab('processing')} />

        <Card padding="md">
          <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-4">
            <Field label="رقم العملية" value={<span dir="ltr" className="font-mono tabular-nums">{data.operationNumber}</span>} />
            <Field label="نوع العملية" value={getOperationTypeLabel(data.operationType)} />
            <Field label="الحالة" value={<OperationStatusPair status={data.status} processingState={processingState} />} />
            <Field label="تاريخ العملية" value={formatDate(data.operationDate)} />
            <Field label="تاريخ الاعتماد" value={data.approvedAt ? formatDateTime(data.approvedAt) : '—'} />
            <Field label="تاريخ التنفيذ" value={data.executedAt ? formatDateTime(data.executedAt) : '—'} />
            <Field label="الفترة المالية" value={data.fiscalPeriodId ? String(data.fiscalPeriodId) : '—'} />
          </div>
        </Card>

        <Tabs
          value={tab}
          onChange={setTab}
          tabs={[
            {
              key: 'lines',
              label: 'السطور',
              content: (
                <Card padding="md">
                  <div className="flex flex-col gap-3">
                    <p className="text-body-sm text-[var(--color-on-surface-variant)]">
                      سطور العملية ونموذج التعديل الخاص بها في شاشة النوع.
                    </p>
                    <div>
                      <Button
                        variant="outline"
                        size="sm"
                        icon={<ArrowLeft size={16} />}
                        onClick={() => navigate(`${config.routeBase}/${data.assetOperationId}`)}
                      >
                        عرض السطور والإجراءات
                      </Button>
                    </div>
                  </div>
                </Card>
              ),
            },
            {
              key: 'processing',
              label: 'الترحيل',
              content: (
                <ProcessingPanel
                  assetOperationId={data.assetOperationId}
                  processing={data.processing}
                  onChanged={() => refetch()}
                />
              ),
            },
            {
              key: 'journal',
              label: 'القيود',
              content: <JournalLinksPanel assetOperationId={data.assetOperationId} />,
            },
            {
              key: 'history',
              label: 'السجل',
              content: <HistoryPanel assetOperationId={data.assetOperationId} />,
            },
          ]}
        />
      </div>
    </Page>
  );
}

function Field({ label, value }: { label: string; value: ReactNode }) {
  return (
    <div className="flex flex-col gap-1">
      <span className="text-label-sm text-[var(--color-on-surface-variant)]">{label}</span>
      <span className="text-body-md text-[var(--color-on-surface)]">{value}</span>
    </div>
  );
}
