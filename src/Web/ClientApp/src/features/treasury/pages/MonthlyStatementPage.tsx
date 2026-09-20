// Monthly statement — US4: month + fund selectors, summary, vouchers + clearings tables
import { useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { Button, MoneyDisplay, Loading, EmptyState, Input, Select, Page } from '@/components/ui';
import { FundsClient } from '../../../web-api-client';
import { formatDate } from '@/shared/utils/formatters';
import { getQueryErrorMessage } from '@/shared/api/query-error';
import { apiFetchFn } from '@/shared/api/http';

const fundsClient = new FundsClient(undefined, apiFetchFn);

// BLOCKED (B1-F0.7): neither the backend nor the generated client exposes a
// monthly-statement endpoint for deposit slips. The query fails explicitly so the
// page renders its error state instead of fabricated data.
interface MonthlyStatementSummary {
  totalDeposited?: number;
  totalCleared?: number;
  totalBounced?: number;
  totalCashCollections?: number;
  totalCheckCollections?: number;
  totalUnderCollection?: number;
}

interface MonthlyStatement {
  summary?: MonthlyStatementSummary;
  vouchers?: unknown[];
  clearings?: unknown[];
}

export default function MonthlyStatementPage() {
  const now = new Date();
  const [year, setYear] = useState(now.getFullYear());
  const [month, setMonth] = useState(now.getMonth() + 1);
  const [fundId, setFundId] = useState<number | undefined>();

  const { data: funds = [] } = useQuery({
    queryKey: ['funds'],
    queryFn: () => fundsClient.fundsAll(),
  });

  const { data: statement, isLoading, isError: isStatementError, error: statementError, refetch: refetchStatement } = useQuery({
    queryKey: ['monthly-statement', year, month, fundId],
    queryFn: (): Promise<MonthlyStatement> => {
      throw new Error('كشف الحساب الشهري غير متوفر: نقطة النهاية غير مطبقة في الخادم');
    },
    enabled: fundId != null,
  });

  const hasData = statement && (
    (statement.summary?.totalDeposited ?? 0) > 0 ||
    (statement.summary?.totalCleared ?? 0) > 0 ||
    (statement.vouchers?.length ?? 0) > 0
  );

  return (
    <Page title="كشف حساب شهري">

      <div className="flex gap-4 items-end">
        <Input
          label="السنة"
          type="number"
          value={year}
          onChange={(e) => setYear(Number(e.target.value))}
        />
        <Select
          label="الشهر"
          value={month}
          onChange={(e) => setMonth(Number(e.target.value))}
          options={Array.from({ length: 12 }, (_, i) => ({ value: String(i + 1), label: String(i + 1) }))}
        />
        <Select
          label="الصندوق"
          value={fundId ?? ''}
          onChange={(e) => setFundId(e.target.value ? Number(e.target.value) : undefined)}
          options={[
            { value: '', label: '— اختر الصندوق —' },
            ...funds.map((f) => ({ value: String(f.id), label: f.name })),
          ]}
        />
      </div>

      {fundId == null ? (
        <EmptyState message="اختر صندوقاً لعرض الكشف" />
      ) : isLoading ? (
        <Loading />
      ) : isStatementError ? (
        <div className="p-4 text-center flex flex-col items-center gap-2">
          <p className="text-sm text-[var(--color-error)]">{getQueryErrorMessage(statementError)}</p>
          <Button variant="outline" size="sm" onClick={() => refetchStatement()}>إعادة المحاولة</Button>
        </div>
      ) : !hasData ? (
        <EmptyState message="لا توجد بيانات لهذا الشهر" />
      ) : (
        <>
          {/* Summary */}
          <div className="grid grid-cols-3 md:grid-cols-6 gap-4 text-sm border rounded p-4">
            <div>
              <span className="text-muted-foreground block">تحصيل نقدي</span>
              <MoneyDisplay value={statement!.summary?.totalCashCollections ?? 0} />
            </div>
            <div>
              <span className="text-muted-foreground block">تحصيل شيكات</span>
              <MoneyDisplay value={statement!.summary?.totalCheckCollections ?? 0} />
            </div>
            <div>
              <span className="text-muted-foreground block">مودع</span>
              <MoneyDisplay value={statement!.summary?.totalDeposited ?? 0} />
            </div>
            <div>
              <span className="text-muted-foreground block">تحت التحصيل</span>
              <MoneyDisplay value={statement!.summary?.totalUnderCollection ?? 0} />
            </div>
            <div>
              <span className="text-muted-foreground block">محصّل</span>
              <MoneyDisplay value={statement!.summary?.totalCleared ?? 0} />
            </div>
            <div>
              <span className="text-muted-foreground block">مرتجع</span>
              <MoneyDisplay value={statement!.summary?.totalBounced ?? 0} />
            </div>
          </div>

          {/* Vouchers table */}
          {(statement!.vouchers?.length ?? 0) > 0 && (
            <div>
              <h2 className="text-lg font-semibold mb-2">سندات الإيراد</h2>
              <div className="border rounded divide-y">
                <div className="flex gap-4 px-4 py-2 text-sm font-medium text-muted-foreground bg-muted/30">
                  <span className="w-24">الرقم</span>
                  <span className="w-32">التاريخ</span>
                  <span className="flex-1">المستلم</span>
                  <span className="w-20">الطريقة</span>
                  <span className="w-24 text-end">المبلغ</span>
                </div>
                {statement!.vouchers?.map((v: Record<string, unknown>) => (
                  <div key={String(v.id)} className="flex gap-4 px-4 py-3 text-sm">
                    <span className="w-24 font-medium tabular-nums">{String(v.voucherNumber)}</span>
                    <span className="w-32">{formatDate(String(v.receivedDate))}</span>
                    <span className="flex-1">{String(v.receivedFrom)}</span>
                    <span className="w-20">{String(v.paymentMethodLabel)}</span>
                    <span className="w-24 text-end">
                      <MoneyDisplay value={Number(v.totalAmount ?? 0)} />
                    </span>
                  </div>
                ))}
              </div>
            </div>
          )}

          {/* Clearings table */}
          {(statement!.clearings?.length ?? 0) > 0 && (
            <div>
              <h2 className="text-lg font-semibold mb-2">التحصيلات</h2>
              <div className="border rounded divide-y">
                <div className="flex gap-4 px-4 py-2 text-sm font-medium text-muted-foreground bg-muted/30">
                  <span className="w-24">رقم الشيك</span>
                  <span className="w-32">البنك</span>
                  <span className="flex-1">تاريخ التحصيل</span>
                  <span className="w-24 text-end">المبلغ</span>
                </div>
                {statement!.clearings?.map((c: Record<string, unknown>, i: number) => (
                  <div key={i} className="flex gap-4 px-4 py-3 text-sm">
                    <span className="w-24 tabular-nums">{String(c.checkNumber)}</span>
                    <span className="w-32">{String(c.bankName)}</span>
                    <span className="flex-1">{formatDate(String(c.clearedAt))}</span>
                    <span className="w-24 text-end">
                      <MoneyDisplay value={Number(c.amount ?? 0)} />
                    </span>
                  </div>
                ))}
              </div>
            </div>
          )}
        </>
      )}
    </Page>
  );
}
