import { useState } from 'react';
import { useNavigate, useParams } from 'react-router-dom';
import { Pencil } from 'lucide-react';
import { Button } from '@/components/ui/Button';
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/Card';
import { DataGrid } from '@/components/ui/DataGrid';
import { Page } from '@/components/ui/Page';
import { getQueryErrorMessage } from '@/shared/api/query-error';
import { formatDate } from '@/shared/utils/formatters';
import { OperationDetailShell } from '../../../operations/components/OperationDetailShell';
import type { TransferLineResponse } from '../../../operations/shared/types';
import { useTransferDetail } from '../hooks/useTransfers';

export function TransferDetailPage() {
  const navigate = useNavigate();
  const { id } = useParams<{ id: string }>();
  const assetOperationId = Number(id);
  const [linePage, setLinePage] = useState(1);
  const { data, isLoading, error, refetch } = useTransferDetail(assetOperationId, linePage);

  if (isLoading && !data) return <Page title="تفاصيل التحويل" loading />;
  if (error || !data) {
    return (
      <Page
        title="تفاصيل التحويل"
        error={error ? getQueryErrorMessage(error) : 'التحويل غير موجود'}
        onRetry={() => refetch()}
      >
        <span />
      </Page>
    );
  }

  const transfer = data.transfer;

  return (
    <OperationDetailShell
      type="Transfer"
      assetOperationId={assetOperationId}
      operationNumber={transfer.operationNumber}
      status={transfer.status}
      operationDate={formatDate(transfer.operationDate)}
      rowVersion={transfer.rowVersion}
      onChanged={() => refetch()}
      disabledReason={transfer.status === 'Draft' ? undefined : 'لا يمكن تعديل التحويل في حالته الحالية.'}
      extraActions={
        transfer.status === 'Draft' ? (
          <Button
            variant="outline"
            size="sm"
            icon={<Pencil size={16} />}
            onClick={() => navigate(`/assets/transfers/${assetOperationId}/edit`)}
          >
            تعديل
          </Button>
        ) : null
      }
      summaryFields={[
        { label: 'السبب', value: transfer.reason ?? '—' },
        { label: 'ملاحظات', value: transfer.notes ?? '—' },
      ]}
    >
      <Card padding="none">
        <CardHeader>
          <CardTitle>السطور ({data.totalLineCount})</CardTitle>
        </CardHeader>
        <CardContent className="p-0">
          <DataGrid<TransferLineResponse>
            data={data.lines}
            rowKey={(row) => row.lineNumber}
            loading={isLoading}
            emptyMessage="لا توجد سطور بعد"
            pagination={{ pageIndex: linePage - 1, pageSize: data.linePageSize }}
            totalItems={data.totalLineCount}
            onPageChange={(pageIndex) => setLinePage(pageIndex + 1)}
            columns={[
              {
                id: 'lineNumber',
                accessorKey: 'lineNumber',
                header: 'رقم السطر',
                width: 90,
                align: 'center',
              },
              {
                id: 'assetCode',
                accessorKey: 'assetCode',
                header: 'الأصل',
                cell: (row) => row.assetCode,
              },
              {
                id: 'fromLocationName',
                accessorKey: 'fromLocationName',
                header: 'من موقع',
                cell: (row) => row.fromLocationName ?? '—',
              },
              {
                id: 'toLocationName',
                accessorKey: 'toLocationName',
                header: 'إلى موقع',
                cell: (row) => row.toLocationName ?? '—',
              },
              {
                id: 'fromEmployeeName',
                accessorKey: 'fromEmployeeName',
                header: 'من موظف',
                cell: (row) => row.fromEmployeeName ?? '—',
              },
              {
                id: 'toEmployeeName',
                accessorKey: 'toEmployeeName',
                header: 'إلى موظف',
                cell: (row) => row.toEmployeeName ?? '—',
              },
              {
                id: 'toDepartmentName',
                accessorKey: 'toDepartmentName',
                header: 'إلى إدارة',
                cell: (row) => row.toDepartmentName ?? '—',
              },
              {
                id: 'occurredAt',
                accessorKey: 'occurredAt',
                header: 'وقت التنفيذ',
                width: 160,
                cell: (row) => (row.occurredAt ? formatDate(row.occurredAt) : '—'),
              },
            ]}
          />
        </CardContent>
      </Card>
    </OperationDetailShell>
  );
}
