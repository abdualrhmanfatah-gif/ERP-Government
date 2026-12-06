import { useState } from 'react';
import { useParams } from 'react-router-dom';
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/Card';
import { DataGrid } from '@/components/ui/DataGrid';
import { Page } from '@/components/ui/Page';
import { getQueryErrorMessage } from '@/shared/api/query-error';
import { formatCurrency, formatDate } from '@/shared/utils/formatters';
import { OperationDetailShell } from '../../operations/components/OperationDetailShell';
import {
  labelFor,
  missedPeriodsPolicyLabels,
  prorationConventionLabels,
  depreciationMethodLabels,
} from '../../operations/shared/enums';
import type { DepreciationLineResponse } from '../../operations/shared/types';
import { useDepreciationLines, useDepreciationRun } from '../hooks/useDepreciation';

export function DepreciationDetailPage() {
  const { id } = useParams<{ id: string }>();
  const assetOperationId = Number(id);
  const [linePage, setLinePage] = useState(1);
  const header = useDepreciationRun(assetOperationId);
  const lines = useDepreciationLines(assetOperationId, linePage);
  const { data, isLoading, error, refetch } = header;

  if (isLoading && !data) return <Page title="تفاصيل تشغيل الإهلاك" loading />;
  if (error || !data) {
    return (
      <Page
        title="تفاصيل تشغيل الإهلاك"
        error={error ? getQueryErrorMessage(error) : 'المستند غير موجود'}
        onRetry={() => refetch()}
      >
        <span />
      </Page>
    );
  }

  return (
    <OperationDetailShell
      type="Depreciation"
      assetOperationId={assetOperationId}
      operationNumber={data.operationNumber}
      status={data.status}
      operationDate={formatDate(data.operationDate)}
      rowVersion={data.rowVersion}
      onChanged={() => {
        refetch();
        lines.refetch();
      }}
      disabledReason="تشغيل الإهلاك يُنشأ من شاشة التشغيل ولا يُعدّل يدوياً."
      summaryFields={[
        { label: 'من فترة', value: formatDate(data.periodFrom) },
        { label: 'إلى فترة', value: formatDate(data.periodTo) },
        {
          label: 'سياسة الفترات الفائتة',
          value: data.missedPeriodsPolicy
            ? labelFor(missedPeriodsPolicyLabels, data.missedPeriodsPolicy)
            : '—',
        },
        { label: 'الأصول المعالجة', value: String(data.processedAssetCount) },
        { label: 'إجمالي الإهلاك', value: formatCurrency(data.totalAmount) },
      ]}
    >
      <Card padding="none">
        <CardHeader>
          <CardTitle>السطور ({data.lineCount})</CardTitle>
        </CardHeader>
        <CardContent className="p-0">
          <DataGrid<DepreciationLineResponse>
            data={lines.data?.items ?? []}
            rowKey={(row) => row.assetId}
            loading={lines.isFetching}
            error={lines.error ? getQueryErrorMessage(lines.error) : undefined}
            onRetry={() => lines.refetch()}
            emptyMessage="لا توجد سطور إهلاك"
            pagination={{ pageIndex: linePage - 1, pageSize: lines.data?.pageSize ?? 50 }}
            totalItems={lines.data?.totalCount ?? 0}
            onPageChange={(pageIndex) => setLinePage(pageIndex + 1)}
            columns={[
              { id: 'assetCode', accessorKey: 'assetCode', header: 'كود الأصل', width: 130 },
              { id: 'assetName', accessorKey: 'assetName', header: 'اسم الأصل' },
              {
                id: 'method',
                accessorKey: 'method',
                header: 'الطريقة',
                cell: (row) => labelFor(depreciationMethodLabels, row.method),
              },
              {
                id: 'calculationFrom',
                accessorKey: 'calculationFrom',
                header: 'من',
                width: 110,
                cell: (row) => formatDate(row.calculationFrom),
              },
              {
                id: 'calculationTo',
                accessorKey: 'calculationTo',
                header: 'إلى',
                width: 110,
                cell: (row) => formatDate(row.calculationTo),
              },
              {
                id: 'amount',
                header: 'مبلغ الإهلاك',
                align: 'left',
                width: 150,
                cell: (row) => formatCurrency(row.amount),
              },
              {
                id: 'prorationConvention',
                accessorKey: 'prorationConvention',
                header: 'أساس التوزيع',
                cell: (row) => labelFor(prorationConventionLabels, row.prorationConvention),
              },
            ]}
          />
        </CardContent>
      </Card>
    </OperationDetailShell>
  );
}
