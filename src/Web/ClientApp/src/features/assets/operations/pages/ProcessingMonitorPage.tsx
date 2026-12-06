import { useMemo, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import {
  Button,
  DataGrid,
  FilterBar,
  FilterDate,
  FilterSelect,
  Page,
  Switch,
} from '@/components/ui';
import { getQueryErrorMessage } from '@/shared/api/query-error';
import { formatDateTime } from '@/shared/utils/formatters';
import {
  getOperationTypeLabel,
  operationTypeLabels,
  processingEffectLabels,
  processingStageLabels,
} from '../../shared/status';
import type { OperationType, ProcessingStatusItem } from '../shared/types';
import { useProcessingMonitor } from '../hooks/useOperations';
import { OperationStatusPair } from '../components/OperationStatusBadges';
import { ProcessingPanel } from '../components/OperationPanels';

const typeOptions = (Object.keys(operationTypeLabels) as OperationType[]).map((value) => ({
  value,
  label: operationTypeLabels[value],
}));

const stageOptions = Object.entries(processingStageLabels).map(([value, label]) => ({ value, label }));
const effectOptions = Object.entries(processingEffectLabels).map(([value, label]) => ({ value, label }));

export function ProcessingMonitorPage() {
  const navigate = useNavigate();
  const [failedOnly, setFailedOnly] = useState(true);
  const [type, setType] = useState('');
  const [stage, setStage] = useState('');
  const [effect, setEffect] = useState('');
  const [fromDate, setFromDate] = useState('');
  const [toDate, setToDate] = useState('');
  const [page, setPage] = useState(1);
  const [selected, setSelected] = useState<ProcessingStatusItem | null>(null);

  const { data, isLoading, isFetching, error, refetch } = useProcessingMonitor({
    failedOnly,
    type: (type as OperationType) || undefined,
    stage: stage || undefined,
    effect: effect || undefined,
    fromDate: fromDate || undefined,
    toDate: toDate || undefined,
    page,
  });

  const rows = useMemo(() => data?.items ?? [], [data]);
  const hasFilters = Boolean(type || stage || effect || fromDate || toDate || !failedOnly);

  return (
    <Page
      title="متابعة الترحيل"
      description="المراحل التي فشل ترحيلها، الأقدم محاولة أولاً، مع إمكانية إعادة المحاولة الآمنة."
      maxWidth="full"
      loading={isLoading && !data}
      toolbar={
        <FilterBar
          hasFilters={hasFilters}
          onClear={() => {
            setFailedOnly(true);
            setType('');
            setStage('');
            setEffect('');
            setFromDate('');
            setToDate('');
            setPage(1);
          }}
        >
          <div className="flex items-center gap-2">
            <Switch checked={failedOnly} onChange={(checked) => { setFailedOnly(checked); setPage(1); }} label="الفاشلة فقط" />
          </div>
          <FilterSelect label="نوع العملية" value={type} onChange={(value) => { setType(value); setPage(1); }} options={typeOptions} placeholder="كل الأنواع" />
          <FilterSelect label="المرحلة" value={stage} onChange={(value) => { setStage(value); setPage(1); }} options={stageOptions} placeholder="كل المراحل" />
          <FilterSelect label="الأثر" value={effect} onChange={(value) => { setEffect(value); setPage(1); }} options={effectOptions} placeholder="كل الآثار" />
          <FilterDate label="من تاريخ" value={fromDate} onChange={(value) => { setFromDate(value); setPage(1); }} />
          <FilterDate label="إلى تاريخ" value={toDate} onChange={(value) => { setToDate(value); setPage(1); }} />
        </FilterBar>
      }
    >
      <div className="flex flex-col gap-4">
        <DataGrid<ProcessingStatusItem>
          data={rows}
          rowKey={(row) => row.assetOperationId}
          onRowClick={(row) => setSelected(row)}
          selectedRowKey={selected?.assetOperationId ?? null}
          loading={isFetching && !isLoading}
          error={error ? getQueryErrorMessage(error) : undefined}
          onRetry={() => refetch()}
          emptyMessage={failedOnly ? 'لا توجد عمليات فشل ترحيلها' : 'لا توجد عمليات مطابقة'}
          pagination={{ pageIndex: page - 1, pageSize: data?.pageSize ?? 20 }}
          totalItems={data?.totalCount ?? 0}
          onPageChange={(pageIndex) => setPage(pageIndex + 1)}
          columns={[
            { id: 'operationNumber', accessorKey: 'operationNumber', header: 'رقم العملية', width: 130, cell: (row) => <span dir="ltr" className="tabular-nums font-mono">{row.operationNumber}</span> },
            { id: 'operationType', accessorKey: 'operationType', header: 'نوع العملية', cell: (row) => getOperationTypeLabel(row.operationType) },
            {
              id: 'status',
              accessorKey: 'status',
              header: 'الحالة',
              width: 220,
              cell: (row) => <OperationStatusPair status={row.status} processingState={row.processing.state} />,
            },
            { id: 'executedAt', accessorKey: 'executedAt', header: 'تاريخ التنفيذ', width: 160, cell: (row) => (row.executedAt ? formatDateTime(row.executedAt) : '—') },
            {
              id: 'failedStage',
              header: 'المرحلة الفاشلة',
              cell: (row) => {
                const failed = row.processing.stages.find((item) => item.state === 'NeedsIntervention');
                return failed
                  ? `${processingStageLabels[failed.stage] ?? failed.stage} — ${processingEffectLabels[failed.effect] ?? failed.effect}`
                  : '—';
              },
            },
            {
              id: 'actions',
              header: 'إجراء',
              width: 150,
              cell: (row) => (
                <Button
                  variant="outline"
                  size="sm"
                  onClick={(event) => {
                    event.stopPropagation();
                    navigate(`/assets/operations/${row.assetOperationId}`);
                  }}
                >
                  تفاصيل العملية
                </Button>
              ),
            },
          ]}
        />

        {selected ? (
          <section className="rounded-xl border border-[var(--color-container-border)] p-4">
            <h2 className="mb-3 text-headline-sm text-[var(--color-on-surface)]">
              تفاصيل ترحيل العملية {selected.operationNumber}
            </h2>
            <ProcessingPanel
              assetOperationId={selected.assetOperationId}
              processing={selected.processing}
              onChanged={() => {
                setSelected(null);
                refetch();
              }}
            />
          </section>
        ) : null}
      </div>
    </Page>
  );
}
