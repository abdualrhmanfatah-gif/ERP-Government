import { useState } from 'react';
import { useParams } from 'react-router-dom';
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/Card';
import { DataGrid } from '@/components/ui/DataGrid';
import { Page } from '@/components/ui/Page';
import { getQueryErrorMessage } from '@/shared/api/query-error';
import { formatCurrency, formatDate } from '@/shared/utils/formatters';
import { OperationDetailShell } from '../../../operations/components/OperationDetailShell';
import { disposalMethodLabels, labelFor } from '../../../operations/shared/enums';
import type { DisposalLineResponse } from '../../../operations/shared/types';
import { useDisposalDetail } from '../hooks/useDisposals';

export function DisposalDetailPage() {
  const { id } = useParams<{ id: string }>();
  const assetOperationId = Number(id);
  const [linePage, setLinePage] = useState(1);
  const { data, isLoading, error, refetch } = useDisposalDetail(assetOperationId, linePage);

  if (isLoading && !data) return <Page title="تفاصيل الاستبعاد" loading />;
  if (error || !data) {
    return (
      <Page
        title="تفاصيل الاستبعاد"
        error={error ? getQueryErrorMessage(error) : 'المستند غير موجود'}
        onRetry={() => refetch()}
      >
        <span />
      </Page>
    );
  }

  const disposal = data.disposal;

  return (
    <OperationDetailShell
      type="Disposal"
      assetOperationId={assetOperationId}
      operationNumber={disposal.operationNumber}
      status={disposal.status}
      operationDate={formatDate(disposal.operationDate)}
      rowVersion={disposal.rowVersion}
      onChanged={() => refetch()}
      disabledReason="لا يمكن تعديل مستند الاستبعاد بعد الإنشاء؛ استخدم العكس عند الاكتمال."
      summaryFields={[
        { label: 'مرجع القرار', value: disposal.decisionReference },
        { label: 'السبب', value: disposal.reason ?? '—' },
        {
          label: 'إجمالي الربح/الخسارة',
          value: formatCurrency(disposal.totalGainOrLoss),
        },
        { label: 'ملاحظات', value: disposal.notes ?? '—' },
      ]}
    >
      <Card padding="none">
        <CardHeader>
          <CardTitle>السطور ({data.totalLineCount})</CardTitle>
        </CardHeader>
        <CardContent className="p-0">
          <DataGrid<DisposalLineResponse>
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
              { id: 'assetCode', accessorKey: 'assetCode', header: 'الأصل' },
              {
                id: 'disposalMethod',
                accessorKey: 'disposalMethod',
                header: 'طريقة الاستبعاد',
                cell: (row) => labelFor(disposalMethodLabels, row.disposalMethod),
              },
              {
                id: 'bookValueAtDisposal',
                header: 'القيمة الدفترية',
                align: 'left',
                width: 150,
                cell: (row) => formatCurrency(row.bookValueAtDisposal),
              },
              {
                id: 'saleProceedsBase',
                header: 'المتحصلات (أساسية)',
                align: 'left',
                width: 160,
                cell: (row) => formatCurrency(row.saleProceedsBase),
              },
              {
                id: 'disposalCostBase',
                header: 'تكلفة الاستبعاد',
                align: 'left',
                width: 150,
                cell: (row) => formatCurrency(row.disposalCostBase),
              },
              {
                id: 'gainOrLoss',
                header: 'الربح/الخسارة',
                align: 'left',
                width: 150,
                cell: (row) => formatCurrency(row.gainOrLoss),
              },
              {
                id: 'exclusionDocumentReference',
                header: 'مستند الإخراج',
                cell: (row) => row.exclusionDocumentReference ?? '—',
              },
            ]}
          />
        </CardContent>
      </Card>
    </OperationDetailShell>
  );
}
