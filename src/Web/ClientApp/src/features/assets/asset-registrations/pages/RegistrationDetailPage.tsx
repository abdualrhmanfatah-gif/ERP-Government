import { useState, type FormEvent } from 'react';
import { useNavigate, useParams, useSearchParams } from 'react-router-dom';
import { Button } from '@/components/ui/Button';
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/Card';
import { DataGrid } from '@/components/ui/DataGrid';
import { DatePicker } from '@/components/ui/DatePicker';
import { Dialog } from '@/components/ui/Dialog';
import { Input } from '@/components/ui/Input';
import { Page } from '@/components/ui/Page';
import { Select } from '@/components/ui/Select';
import { Tabs } from '@/components/ui/Tabs';
import { Alert, MoneyDisplay } from '@/components/ui';
import { usePermission } from '@/shared/hooks/usePermission';
import { getQueryErrorMessage } from '@/shared/api/query-error';
import { formatDate, formatDateTime, formatNumber } from '@/shared/utils/formatters';
import { useAssetsList } from '../../assets/hooks/useAssets';
import { useAssetGroupsList } from '../../asset-groups/hooks/useAssetGroups';
import { useAccountsList } from '@/features/accounting/hooks/useAccountsList';
import { useCurrenciesList } from '@/features/accounting/hooks/useCurrenciesList';
import { usePartiesList } from '@/features/parties/hooks/useParties';
import { useReceiptsList, useReceiptDetail } from '../../asset-receipts/hooks/useReceipts';
import { useCountsList, useCountLines } from '../../asset-counts/hooks/useCounts';
import { OperationDetailShell } from '../../operations/components/OperationDetailShell';
import {
  acquisitionTypeLabels,
  labelFor,
  optionsFor,
  registrationSourceLabels,
  registrationSourceSelectionLabels,
} from '../../operations/shared/enums';
import { fieldErrorsFrom } from '../../operations/shared/form-errors';
import type {
  AssetReceiptLineResponse,
  AssetRegistrationLineResponse,
  CountLineResponse,
} from '../../operations/shared/types';
import {
  useAddRegistrationLine,
  useRegistrationDetail,
  useUpdateRegistration,
} from '../hooks/useRegistrations';

const emptyLine = {
  assetGroupId: '',
  acquisitionType: 'Purchase',
  acquisitionDate: '',
  sourcePartyId: '',
  documentNumber: '',
  currencyId: '',
  purchaseCost: '',
  additionalCosts: '0',
  measurementAmount: '',
  exchangeRate: '',
  exchangeRateDate: '',
  accumulatedDepreciation: '0',
  accumulatedImpairment: '0',
  residualValueBaseAmount: '',
  availableForUseDate: '',
  notes: '',
};

/** Q14: edits the header while the document is still a Draft. */
function HeaderEditDialog(props: {
  assetOperationId: number;
  operationDate: string;
  sourceType: string;
  counterAccountId: number;
  documentNumber?: string;
  notes?: string;
  rowVersion: string;
  lineCount: number;
  onClose: () => void;
  onSaved: () => void;
}) {
  const {
    assetOperationId,
    operationDate,
    sourceType,
    counterAccountId,
    documentNumber,
    notes,
    rowVersion,
    lineCount,
    onClose,
    onSaved,
  } = props;
  const update = useUpdateRegistration(assetOperationId);
  const { data: accounts } = useAccountsList({ isActive: true, isPostable: true });
  const [form, setForm] = useState({
    operationDate,
    sourceType,
    counterAccountId: counterAccountId ? String(counterAccountId) : '',
    documentNumber: documentNumber ?? '',
    notes: notes ?? '',
  });
  const [touched, setTouched] = useState(false);
  const errors = fieldErrorsFrom(update.error);
  const sourceLocked = lineCount > 0;

  const set = (field: keyof typeof form, value: string) =>
    setForm((prev) => ({ ...prev, [field]: value }));

  const operationDateError =
    touched && !form.operationDate ? 'تاريخ العملية مطلوب' : undefined;
  const counterAccountError =
    touched && !form.counterAccountId
      ? 'الحساب المقابل مطلوب لعملية التسجيل'
      : undefined;
  const documentNumberError =
    touched && form.sourceType === 'Direct' && !form.documentNumber
      ? 'التسجيل المباشر يتطلب مرجع مستند مبرِّر'
      : undefined;

  const submit = (event: FormEvent) => {
    event.preventDefault();
    setTouched(true);
    if (!form.operationDate) return;
    if (!form.counterAccountId) return;
    if (form.sourceType === 'Direct' && !form.documentNumber) return;
    update.mutate(
      {
        operationDate: form.operationDate,
        sourceType: form.sourceType,
        counterAccountId: Number(form.counterAccountId),
        documentNumber: form.documentNumber || undefined,
        notes: form.notes || undefined,
        rowVersion,
      },
      {
        onSuccess: () => {
          onClose();
          onSaved();
        },
      },
    );
  };

  return (
    <Dialog
      open
      onClose={onClose}
      title="تعديل رأس التسجيل"
      footer={
        <>
          <Button variant="ghost" onClick={onClose} disabled={update.isPending}>
            تراجع
          </Button>
          <Button variant="primary" loading={update.isPending} onClick={submit}>
            حفظ
          </Button>
        </>
      }
    >
      <div className="grid grid-cols-1 gap-3 md:grid-cols-2">
        <DatePicker
          label="تاريخ العملية"
          value={form.operationDate}
          onChange={(value) => set('operationDate', value)}
          error={errors.operationDate ?? operationDateError}
          required
        />
        <div className="flex flex-col gap-1.5">
          <Select
            label="المصدر"
            value={form.sourceType}
            onChange={(event) => set('sourceType', event.target.value)}
            options={optionsFor(registrationSourceSelectionLabels)}
            error={errors.sourceType}
            disabled={sourceLocked}
          />
          {sourceLocked ? (
            <p className="text-body-sm text-[var(--color-on-surface-variant)]">
              يُقفل المصدر بعد إضافة البنود
            </p>
          ) : null}
        </div>
        <Select
          label="الحساب المقابل"
          value={form.counterAccountId}
          onChange={(event) => set('counterAccountId', event.target.value)}
          options={(accounts ?? []).map((account) => ({
            value: String(account.id),
            label: `${account.code} — ${account.nameAr ?? account.name ?? ''}`,
          }))}
          error={errors.counterAccountId ?? counterAccountError}
          required
        />
        <div className="flex flex-col gap-1.5">
          <Input
            label="رقم المستند"
            value={form.documentNumber}
            onChange={(event) => set('documentNumber', event.target.value)}
            error={errors.documentNumber ?? documentNumberError}
            required={form.sourceType === 'Direct'}
          />
          {form.sourceType === 'Direct' ? (
            <p className="text-body-sm text-[var(--color-on-surface-variant)]">
              التسجيل المباشر يتطلب مرجع مستند مبرِّر
            </p>
          ) : null}
        </div>
        <Input
          label="ملاحظات"
          value={form.notes}
          onChange={(event) => set('notes', event.target.value)}
          error={errors.notes}
        />
      </div>
      {update.error ? (
        <p role="alert" className="mt-3 text-body-sm text-[var(--color-error)]">
          {getQueryErrorMessage(update.error)}
        </p>
      ) : null}
    </Dialog>
  );
}

/** The receipt's accepted lines; a claimed line cannot be picked (B6-lite). */
function ReceiptLineSelect(props: {
  receiptId: number;
  value: string;
  onSelect: (value: string, line: AssetReceiptLineResponse | null) => void;
  error?: string;
  disabled?: boolean;
}) {
  const { receiptId, value, onSelect, error, disabled } = props;
  const { data } = useReceiptDetail(receiptId, 1, 200);
  const lines = (data?.lines ?? []).filter((l) => l.inspectionStatus === 'Accepted');

  return (
    <Select
      label="سطر الاستلام"
      value={value}
      onChange={(event) => {
        const selected = lines.find((l) => String(l.id) === event.target.value) ?? null;
        onSelect(event.target.value, selected);
      }}
      options={[
        { value: '', label: 'اختر سطر الاستلام' },
        ...lines.map((l) => ({
          value: String(l.id),
          label: `سطر ${l.lineNumber} — ${l.description}${
            l.registeredByOperationId != null ? ` (محجوز: ${l.registeredByOperationNumber})` : ''
          }`,
          disabled: l.registeredByOperationId != null,
        })),
      ]}
      error={error}
      required
      disabled={disabled}
    />
  );
}

/** The count's lines; a claimed line cannot be picked (B6-lite). */
function CountLineSelect(props: {
  countId: number;
  value: string;
  onSelect: (value: string, line: CountLineResponse | null) => void;
  error?: string;
  disabled?: boolean;
}) {
  const { countId, value, onSelect, error, disabled } = props;
  const { data, isLoading } = useCountLines(countId, { page: 1, pageSize: 200 });
  const lines = data?.items ?? [];

  return (
    <Select
      label="سطر الجرد"
      value={value}
      onChange={(event) => {
        const selected = lines.find((l) => String(l.id) === event.target.value) ?? null;
        onSelect(event.target.value, selected);
      }}
      loading={isLoading}
      options={[
        { value: '', label: 'اختر سطر الجرد' },
        ...lines.map((l) => ({
          value: String(l.id),
          label: l.assetId
            ? `سطر ${l.lineNumber} — ${l.assetCode ?? `#${l.assetId}`}${
                l.assetRegistrationOperationId != null ? ' (محجوز)' : ''
              }`
            : `سطر ${l.lineNumber} — ${l.unregisteredDescription ?? 'موجود غير مسجَّل'}`,
          disabled: l.assetRegistrationOperationId != null,
        })),
      ]}
      error={error}
      required
      disabled={disabled}
    />
  );
}

export function RegistrationDetailPage() {
  const { id } = useParams<{ id: string }>();
  const navigate = useNavigate();
  const [searchParams] = useSearchParams();
  const presetAssetId = searchParams.get('assetId');
  const assetOperationId = Number(id);
  const [linePage, setLinePage] = useState(1);
  const { data, isLoading, error, refetch } = useRegistrationDetail(assetOperationId, linePage);
  const addLine = useAddRegistrationLine(assetOperationId);
  const prepare = usePermission('AssetRegistrations.Prepare');

  const { data: assets } = useAssetsList({ status: 'Draft', pageSize: 200 });
  const { data: groups } = useAssetGroupsList({ isActive: true });
  const { data: currencies } = useCurrenciesList({ isActive: true });
  // Recognized cost and the document total are converted to the base currency
  // at execution (documentAmount × exchangeRate); purchase/additional costs stay
  // in the line's own currency.
  const baseCurrencyCode = currencies?.find((currency) => currency.isBase)?.code;
  const { data: parties } = usePartiesList({ isActive: true });
  const { data: completedReceipts } = useReceiptsList({ status: 'Completed' });
  const { data: completedCounts } = useCountsList({ status: 'Completed' });

  const [line, setLine] = useState(emptyLine);
  const [touched, setTouched] = useState(false);
  const [assetId, setAssetId] = useState<string>(presetAssetId ?? '');
  const [selectedReceiptId, setSelectedReceiptId] = useState('');
  const [selectedReceiptLineId, setSelectedReceiptLineId] = useState('');
  const [selectedCountId, setSelectedCountId] = useState('');
  const [selectedCountLineId, setSelectedCountLineId] = useState('');
  const [selectedCountLine, setSelectedCountLine] = useState<CountLineResponse | null>(null);
  const [editHeaderOpen, setEditHeaderOpen] = useState(false);
  const [costMode, setCostMode] = useState<'cost' | 'measurement'>('cost');

  if (isLoading && !data) return <Page title="تفاصيل تسجيل الأصول" loading>{null}</Page>;
  if (error || !data) {
    return (
      <Page
        title="تفاصيل تسجيل الأصول"
        error={error ? getQueryErrorMessage(error) : 'المستند غير موجود'}
        onRetry={() => refetch()}
      >
        <span />
      </Page>
    );
  }

  const registration = data.registration;
  const editable = registration.status === 'Draft' && prepare.hasPermission;
  const sourceType = registration.sourceType;
  const isDirect = sourceType === 'Direct';
  const isOpening = sourceType === 'OpeningBalance';
  const isReceiptSource = sourceType === 'Receipt';
  const isCountSource = sourceType === 'Count';

  const set = (field: keyof typeof line, value: string) =>
    setLine((prev) => ({ ...prev, [field]: value }));

  /** Switching the value path clears the hidden path so stale values never reach the payload. */
  const onCostModeChange = (key: string) => {
    setCostMode(key === 'measurement' ? 'measurement' : 'cost');
    if (key === 'measurement') {
      set('purchaseCost', '');
      set('additionalCosts', '0');
    } else {
      set('measurementAmount', '');
    }
  };

  // The ?assetId= preset only applies to direct/opening documents and must exist
  // in the loaded draft list; otherwise it is ignored with an explanation instead
  // of leaving the select silently blank. Derived during render — no effect needed.
  const untouchedPreset = presetAssetId != null && presetAssetId !== '' && assetId === presetAssetId;
  const presetSourceIgnored = untouchedPreset && !isDirect && !isOpening;
  const presetMissing =
    untouchedPreset && assets != null && !assets.items.some((item) => String(item.id) === assetId);
  const effectiveAssetId = presetSourceIgnored || presetMissing ? '' : assetId;
  const presetNotice = presetSourceIgnored
    ? 'مستند هذا المصدر يستمد أصوله من سطور المصدر، لذا تم تجاهل تحديد الأصل المسبق.'
    : presetMissing
      ? 'الأصل المحدد غير متاح ضمن قائمة الأصول المسودة الحالية.'
      : undefined;

  const assetError =
    touched && !effectiveAssetId && (isDirect || isOpening) ? 'الأصل مطلوب' : undefined;
  const currencyError = touched && !line.currencyId ? 'العملة مطلوبة' : undefined;
  const sourceLineError =
    touched && ((isReceiptSource && !selectedReceiptLineId) || (isCountSource && !selectedCountLineId))
      ? 'سطر المصدر مطلوب'
      : undefined;
  const countGroupError =
    touched && isCountSource && selectedCountLine && !selectedCountLine.assetId && !line.assetGroupId
      ? 'مجموعة الأصول مطلوبة لإنشاء بطاقة الموجود غير المسجَّل'
      : undefined;

  // Only the selected path renders its fields; the visible amount must be filled.
  const costPathError =
    costMode === 'cost'
      ? line.purchaseCost !== '' || Number(line.additionalCosts) > 0
        ? undefined
        : 'أدخل تكلفة الشراء أو تكاليف إضافية'
      : line.measurementAmount !== ''
        ? undefined
        : 'أدخل مبلغ القياس';

  const onAddLine = (event: FormEvent) => {
    event.preventDefault();
    setTouched(true);

    if (isDirect || isOpening) {
      if (!effectiveAssetId || !line.currencyId) return;
    } else if (isReceiptSource) {
      if (!selectedReceiptLineId || !line.currencyId) return;
    } else if (isCountSource) {
      if (!selectedCountLineId || !line.currencyId) return;
      if (selectedCountLine && !selectedCountLine.assetId && !line.assetGroupId) return;
    }

    if (costPathError) return;

    // The line's asset comes from its source when one exists; an unregistered
    // found item takes the card this line creates (FR-039b).
    const sourceAssetId = isReceiptSource
      ? undefined
      : isCountSource
        ? selectedCountLine?.assetId
        : undefined;
    const resolvedAssetId =
      isDirect || isOpening ? Number(effectiveAssetId) : (sourceAssetId ?? undefined);

    addLine.mutate(
      {
        assetId: resolvedAssetId,
        assetGroupId:
          isCountSource && !selectedCountLine?.assetId && line.assetGroupId
            ? Number(line.assetGroupId)
            : undefined,
        sourceAssetReceiptLineId: isReceiptSource ? Number(selectedReceiptLineId) : undefined,
        sourceCountLineId: isCountSource ? Number(selectedCountLineId) : undefined,
        acquisitionType: line.acquisitionType,
        acquisitionDate: line.acquisitionDate || undefined,
        sourcePartyId: line.sourcePartyId ? Number(line.sourcePartyId) : undefined,
        documentNumber: line.documentNumber || undefined,
        currencyId: Number(line.currencyId),
        purchaseCost:
          costMode === 'cost' && line.purchaseCost ? Number(line.purchaseCost) : undefined,
        additionalCosts:
          costMode === 'cost' && line.additionalCosts ? Number(line.additionalCosts) : 0,
        measurementAmount:
          costMode === 'measurement' && line.measurementAmount
            ? Number(line.measurementAmount)
            : undefined,
        exchangeRate: line.exchangeRate ? Number(line.exchangeRate) : undefined,
        exchangeRateDate: line.exchangeRateDate || undefined,
        accumulatedDepreciation:
          isOpening && line.accumulatedDepreciation ? Number(line.accumulatedDepreciation) : 0,
        accumulatedImpairment:
          isOpening && line.accumulatedImpairment ? Number(line.accumulatedImpairment) : 0,
        residualValueBaseAmount: line.residualValueBaseAmount
          ? Number(line.residualValueBaseAmount)
          : undefined,
        availableForUseDate: line.availableForUseDate || undefined,
        notes: line.notes || undefined,
      },
      {
        onSuccess: () => {
          setLine(emptyLine);
          setTouched(false);
          setCostMode('cost');
          setAssetId('');
          setSelectedReceiptId('');
          setSelectedReceiptLineId('');
          setSelectedCountId('');
          setSelectedCountLineId('');
          setSelectedCountLine(null);
          refetch();
        },
      },
    );
  };

  const processingFollowUp =
    registration.processingState === 'Pending' || registration.processingState === 'NeedsIntervention';

  return (
    <OperationDetailShell
      type="Registration"
      assetOperationId={assetOperationId}
      operationNumber={registration.operationNumber}
      status={registration.status}
      operationDate={formatDate(registration.operationDate)}
      rowVersion={registration.rowVersion}
      processingState={registration.processingState}
      onChanged={() => refetch()}
      disabledReason={editable ? undefined : 'لا يمكن تعديل المستند في حالته الحالية.'}
      extraActions={
        <div className="flex gap-2">
          {editable && (
            <Button variant="outline" size="sm" onClick={() => setEditHeaderOpen(true)}>
              تعديل الرأس
            </Button>
          )}
          {processingFollowUp && (
            <Button
              variant="outline"
              size="sm"
              onClick={() => navigate(`/assets/operations/${assetOperationId}`)}
            >
              متابعة الترحيل
            </Button>
          )}
        </div>
      }
      summaryFields={[
        { label: 'المصدر', value: labelFor(registrationSourceLabels, registration.sourceType) },
        { label: 'الحساب المقابل', value: registration.counterAccountName ?? '—' },
        { label: 'رقم المستند', value: registration.documentNumber ?? '—' },
        {
          label: 'التكلفة المعترف بها',
          value: (
            <MoneyDisplay value={registration.totalRecognizedCost} currency={baseCurrencyCode} />
          ),
        },
        { label: 'تاريخ الاعتماد', value: registration.approvedAt ? formatDateTime(registration.approvedAt) : '—' },
        { label: 'تاريخ التنفيذ', value: registration.executedAt ? formatDateTime(registration.executedAt) : '—' },
        { label: 'ملاحظات', value: registration.notes ?? '—', span: 'full' },
      ]}
    >
      <Card padding="none">
        <CardHeader>
          <CardTitle>السطور ({data.totalLineCount})</CardTitle>
        </CardHeader>
        <CardContent className="p-0">
          <DataGrid<AssetRegistrationLineResponse>
            data={data.lines}
            rowKey={(row) => row.id}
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
                cell: (row) => row.assetCode ?? `#${row.assetId}`,
              },
              {
                id: 'source',
                header: 'المصدر',
                width: 110,
                cell: (row) =>
                  row.sourceAssetReceiptLineId
                    ? 'من استلام'
                    : row.sourceCountLineId
                      ? 'من جرد'
                      : '—',
              },
              {
                id: 'acquisitionType',
                accessorKey: 'acquisitionType',
                header: 'نوع الاقتناء',
                cell: (row) => labelFor(acquisitionTypeLabels, row.acquisitionType),
              },
              {
                id: 'currencyCode',
                accessorKey: 'currencyCode',
                header: 'العملة',
                cell: (row) => row.currencyCode ?? '—',
              },
              {
                id: 'purchaseCost',
                header: 'تكلفة الشراء',
                align: 'right',
                width: 140,
                cell: (row) =>
                  row.purchaseCost != null ? (
                    <MoneyDisplay value={row.purchaseCost} currency={row.currencyCode} />
                  ) : (
                    '—'
                  ),
              },
              {
                id: 'additionalCosts',
                header: 'تكاليف إضافية',
                align: 'right',
                width: 140,
                cell: (row) => (
                  <MoneyDisplay value={row.additionalCosts} currency={row.currencyCode} />
                ),
              },
              {
                id: 'recognizedCost',
                header: 'التكلفة المعترف بها',
                align: 'right',
                width: 160,
                cell: (row) =>
                  row.recognizedCost != null ? (
                    <MoneyDisplay value={row.recognizedCost} currency={baseCurrencyCode} />
                  ) : (
                    '—'
                  ),
              },
              {
                id: 'exchangeRate',
                header: 'سعر الصرف',
                align: 'right',
                width: 110,
                cell: (row) =>
                  row.exchangeRate != null ? formatNumber(row.exchangeRate, 6) : '—',
              },
            ]}
          />
        </CardContent>
      </Card>

      {editable ? (
        <Card padding="md">
          <CardHeader>
            <CardTitle>إضافة سطر</CardTitle>
          </CardHeader>
          <CardContent>
            <form
              onSubmit={onAddLine}
              noValidate
              className="flex flex-col gap-[var(--density-compact-section-spacing)]"
            >
              {/* ── بيانات المصدر ── */}
              <div className="flex flex-col gap-[var(--density-compact-field-gap)]">
                <h4 className="text-label-md text-[var(--color-on-surface)]">بيانات المصدر</h4>
                {isDirect || isOpening ? (
                  <div className="grid grid-cols-1 gap-[var(--density-compact-field-gap)] md:grid-cols-3">
                    <Select
                      label="الأصل (مسودات)"
                      value={effectiveAssetId}
                      onChange={(event) => setAssetId(event.target.value)}
                      options={[
                        { value: '', label: 'اختر الأصل' },
                        ...(assets?.items ?? []).map((asset) => ({
                          value: String(asset.id),
                          label: `${asset.code} — ${asset.name}`,
                        })),
                      ]}
                      error={assetError}
                      required
                    />
                  </div>
                ) : isReceiptSource ? (
                  <div className="grid grid-cols-1 gap-[var(--density-compact-field-gap)] md:grid-cols-3">
                    <Select
                      label="إيصال الاستلام"
                      value={selectedReceiptId}
                      onChange={(event) => {
                        setSelectedReceiptId(event.target.value);
                        setSelectedReceiptLineId('');
                      }}
                      options={[
                        { value: '', label: 'اختر الإيصال' },
                        ...(completedReceipts?.items ?? []).map((r) => ({
                          value: String(r.assetOperationId),
                          label: `${r.operationNumber}`,
                        })),
                      ]}
                      required
                    />
                    {selectedReceiptId ? (
                      <ReceiptLineSelect
                        receiptId={Number(selectedReceiptId)}
                        value={selectedReceiptLineId}
                        onSelect={(value) => setSelectedReceiptLineId(value)}
                        error={sourceLineError}
                      />
                    ) : null}
                  </div>
                ) : isCountSource ? (
                  <div className="grid grid-cols-1 gap-[var(--density-compact-field-gap)] md:grid-cols-3">
                    <Select
                      label="الجرد"
                      value={selectedCountId}
                      onChange={(event) => {
                        setSelectedCountId(event.target.value);
                        setSelectedCountLineId('');
                        setSelectedCountLine(null);
                      }}
                      options={[
                        { value: '', label: 'اختر الجرد' },
                        ...(completedCounts?.items ?? []).map((c) => ({
                          value: String(c.assetOperationId),
                          label: `${c.operationNumber}`,
                        })),
                      ]}
                      required
                    />
                    {selectedCountId ? (
                      <CountLineSelect
                        countId={Number(selectedCountId)}
                        value={selectedCountLineId}
                        onSelect={(value, selected) => {
                          setSelectedCountLineId(value);
                          setSelectedCountLine(selected);
                        }}
                        error={sourceLineError}
                      />
                    ) : null}
                  </div>
                ) : null}

                {presetNotice ? <Alert variant="info">{presetNotice}</Alert> : null}

                {isCountSource && selectedCountLine && !selectedCountLine.assetId ? (
                  <>
                    <Alert variant="info">
                      ستُنشأ بطاقة أصل جديدة (مسودة) لهذا الموجود غير المسجَّل من بيانات الجرد،
                      ويجب تحديد مجموعة الأصول.
                    </Alert>
                    <div className="grid grid-cols-1 gap-[var(--density-compact-field-gap)] md:grid-cols-3">
                      <Select
                        label="مجموعة الأصول"
                        value={line.assetGroupId}
                        onChange={(event) => set('assetGroupId', event.target.value)}
                        options={[
                          { value: '', label: 'اختر المجموعة' },
                          ...(groups ?? []).map((group) => ({
                            value: String(group.id),
                            label: `${group.code} — ${group.name}`,
                          })),
                        ]}
                        error={countGroupError}
                        required
                      />
                      <Input
                        label="الوصف (من الجرد)"
                        value={selectedCountLine.unregisteredDescription ?? ''}
                        disabled
                        readOnly
                      />
                      <Input
                        label="الرقم المرصود (من الجرد)"
                        value={selectedCountLine.observedSerialNumber ?? ''}
                        disabled
                        readOnly
                      />
                    </div>
                  </>
                ) : null}
              </div>

              {/* ── بيانات الاقتناء ── */}
              <div className="flex flex-col gap-[var(--density-compact-field-gap)]">
                <h4 className="text-label-md text-[var(--color-on-surface)]">بيانات الاقتناء</h4>
                <div className="grid grid-cols-1 gap-[var(--density-compact-field-gap)] md:grid-cols-3">
                  <Select
                    label="نوع الاقتناء"
                    value={line.acquisitionType}
                    onChange={(event) => set('acquisitionType', event.target.value)}
                    options={optionsFor(acquisitionTypeLabels)}
                    required
                  />
                  <DatePicker
                    label="تاريخ الاقتناء"
                    value={line.acquisitionDate}
                    onChange={(value) => set('acquisitionDate', value)}
                  />
                  <Select
                    label="المورد"
                    value={line.sourcePartyId}
                    onChange={(event) => set('sourcePartyId', event.target.value)}
                    options={[
                      { value: '', label: 'بدون مورد' },
                      ...(parties ?? []).map((party) => ({
                        value: String(party.id),
                        label: `${party.partyCode} — ${party.nameAr}`,
                      })),
                    ]}
                  />
                  <Input
                    label="رقم المستند"
                    value={line.documentNumber}
                    onChange={(event) => set('documentNumber', event.target.value)}
                  />
                  <Select
                    label="العملة"
                    value={line.currencyId}
                    onChange={(event) => set('currencyId', event.target.value)}
                    options={[
                      { value: '', label: 'اختر العملة' },
                      ...(currencies ?? []).map((currency) => ({
                        value: String(currency.id),
                        label: `${currency.code} — ${currency.name}`,
                      })),
                    ]}
                    error={currencyError}
                    required
                  />
                </div>
              </div>

              {/* ── مسارا القيمة متقابلان: يظهر حقل المسار المختار فقط ── */}
              <Tabs
                value={costMode}
                onChange={onCostModeChange}
                tabs={[
                  {
                    key: 'cost',
                    label: 'مسار التكلفة',
                    content: (
                      <div className="grid grid-cols-1 gap-[var(--density-compact-field-gap)] md:grid-cols-3">
                        <Input
                          label="تكلفة الشراء"
                          type="number"
                          step="0.01"
                          value={line.purchaseCost}
                          onChange={(event) => set('purchaseCost', event.target.value)}
                        />
                        <Input
                          label="تكاليف إضافية"
                          type="number"
                          step="0.01"
                          value={line.additionalCosts}
                          onChange={(event) => set('additionalCosts', event.target.value)}
                        />
                      </div>
                    ),
                  },
                  {
                    key: 'measurement',
                    label: 'مسار القياس',
                    content: (
                      <div className="grid grid-cols-1 gap-[var(--density-compact-field-gap)] md:grid-cols-3">
                        <Input
                          label="مبلغ القياس"
                          type="number"
                          step="0.01"
                          value={line.measurementAmount}
                          onChange={(event) => set('measurementAmount', event.target.value)}
                        />
                      </div>
                    ),
                  },
                ]}
              />

              {/* ── سعر الصرف ── */}
              <div className="flex flex-col gap-[var(--density-compact-field-gap)]">
                <h4 className="text-label-md text-[var(--color-on-surface)]">سعر الصرف</h4>
                <div className="grid grid-cols-1 gap-[var(--density-compact-field-gap)] md:grid-cols-3">
                  <Input
                    label="سعر الصرف"
                    type="number"
                    step="0.000001"
                    value={line.exchangeRate}
                    onChange={(event) => set('exchangeRate', event.target.value)}
                  />
                  <DatePicker
                    label="تاريخ سعر الصرف"
                    value={line.exchangeRateDate}
                    onChange={(value) => set('exchangeRateDate', value)}
                  />
                </div>
              </div>

              {/* ── بيانات إضافية ── */}
              <div className="flex flex-col gap-[var(--density-compact-field-gap)]">
                <h4 className="text-label-md text-[var(--color-on-surface)]">بيانات إضافية</h4>
                <div className="grid grid-cols-1 gap-[var(--density-compact-field-gap)] md:grid-cols-3">
                  {isOpening ? (
                    <>
                      <Input
                        label="مجمع الإهلاك الافتتاحي"
                        type="number"
                        step="0.01"
                        value={line.accumulatedDepreciation}
                        onChange={(event) => set('accumulatedDepreciation', event.target.value)}
                      />
                      <Input
                        label="مجمع الهبوط الافتتاحي"
                        type="number"
                        step="0.01"
                        value={line.accumulatedImpairment}
                        onChange={(event) => set('accumulatedImpairment', event.target.value)}
                      />
                    </>
                  ) : null}
                  <Input
                    label="القيمة المتبقية"
                    type="number"
                    step="0.01"
                    value={line.residualValueBaseAmount}
                    onChange={(event) => set('residualValueBaseAmount', event.target.value)}
                  />
                  <DatePicker
                    label="تاريخ الجاهزية للاستخدام"
                    value={line.availableForUseDate}
                    onChange={(value) => set('availableForUseDate', value)}
                  />
                  <Input
                    label="ملاحظات"
                    value={line.notes}
                    onChange={(event) => set('notes', event.target.value)}
                  />
                </div>
              </div>
              {costPathError && touched ? (
                <Alert variant="error" role="alert">
                  {costPathError}
                </Alert>
              ) : null}
              {addLine.error ? (
                <p role="alert" className="text-body-sm text-[var(--color-error)]">
                  {getQueryErrorMessage(addLine.error)}
                </p>
              ) : null}
              <div className="flex justify-end">
                <Button type="submit" variant="primary" size="sm" loading={addLine.isPending}>
                  إضافة السطر
                </Button>
              </div>
            </form>
          </CardContent>
        </Card>
      ) : null}

      {editHeaderOpen && (
        <HeaderEditDialog
          assetOperationId={assetOperationId}
          operationDate={registration.operationDate}
          sourceType={registration.sourceType}
          counterAccountId={registration.counterAccountId}
          documentNumber={registration.documentNumber}
          notes={registration.notes}
          rowVersion={registration.rowVersion}
          lineCount={data.totalLineCount}
          onClose={() => setEditHeaderOpen(false)}
          onSaved={() => refetch()}
        />
      )}
    </OperationDetailShell>
  );
}
