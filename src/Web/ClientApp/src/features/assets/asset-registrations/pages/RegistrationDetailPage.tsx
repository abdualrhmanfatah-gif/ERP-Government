import { useEffect, useState, type FormEvent, type KeyboardEvent as ReactKeyboardEvent, type ReactNode } from 'react';
import { useNavigate, useParams, useSearchParams } from 'react-router-dom';
import { Button } from '@/components/ui/Button';
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/Card';
import { DataGrid, type DataGridColumn } from '@/components/ui/DataGrid';
import { DatePicker } from '@/components/ui/DatePicker';
import { Dialog } from '@/components/ui/Dialog';
import { Input } from '@/components/ui/Input';
import { Page } from '@/components/ui/Page';
import { Select } from '@/components/ui/Select';
import { Combobox } from '@/components/ui/Combobox';
import { Alert, MoneyDisplay } from '@/components/ui';
import { usePermission } from '@/shared/hooks/usePermission';
import { getQueryErrorMessage } from '@/shared/api/query-error';
import { formatDate, formatDateTime, formatNumber } from '@/shared/utils/formatters';
import { useAssetsList } from '../../assets/hooks/useAssets';
import { useAssetGroupsList } from '../../asset-groups/hooks/useAssetGroups';
import { useAccountsList } from '@/features/accounting/hooks/useAccountsList';
import { useCurrenciesList } from '@/features/financial-settings/hooks/useCurrencies';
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
  assetId: '',
  assetGroupId: '',
  acquisitionType: 'Purchase',
  acquisitionDate: '',
  sourcePartyId: '',
  documentNumber: '',
  purchaseCost: '',
  measurementAmount: '',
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
      aria-label="سطر الاستلام"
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
      aria-label="سطر الجرد"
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
            : `سطر ${l.lineNumber} — ${l.unregisteredDescription ?? 'موجود غير مسجَّل'}${
                l.assetRegistrationOperationId != null ? ' (محجوز)' : ''
              }`,
          disabled: l.assetRegistrationOperationId != null,
        })),
      ]}
      error={error}
      required
      disabled={disabled}
    />
  );
}

function LineDetailDialog(props: {
  line: AssetRegistrationLineResponse;
  baseCurrencyCode: string;
  onClose: () => void;
}) {
  const { line, baseCurrencyCode, onClose } = props;
  const items: { label: string; value: ReactNode }[] = [
    { label: 'رقم السطر', value: line.lineNumber },
    { label: 'الأصل', value: line.assetCode ?? `الأصل #${line.assetId}` },
    { label: 'المصدر', value: line.sourceAssetReceiptLineId ? 'من استلام' : line.sourceCountLineId ? 'من جرد' : '—' },
    { label: 'نوع الاقتناء', value: labelFor(acquisitionTypeLabels, line.acquisitionType) },
    { label: 'تكلفة الشراء', value: line.purchaseCost != null ? <MoneyDisplay value={line.purchaseCost} currency={baseCurrencyCode} /> : '—' },
    { label: 'تكاليف إضافية', value: <MoneyDisplay value={line.additionalCosts} currency={baseCurrencyCode} /> },
    { label: 'مبلغ التقييم', value: line.measurementAmount != null ? <MoneyDisplay value={line.measurementAmount} currency={baseCurrencyCode} /> : '—' },
    { label: 'التكلفة المعترف بها (بالعملة الأساسية)', value: line.recognizedCost != null ? <MoneyDisplay value={line.recognizedCost} currency={baseCurrencyCode} /> : '—' },
    { label: 'تاريخ الاقتناء', value: line.acquisitionDate ? formatDate(line.acquisitionDate) : '—' },
    { label: 'الطرف / الجهة', value: line.sourcePartyId != null ? `#${line.sourcePartyId}` : '—' },
    { label: 'رقم المستند', value: line.documentNumber ?? '—' },
    { label: 'تاريخ الجاهزية للاستخدام', value: line.availableForUseDate ? formatDate(line.availableForUseDate) : '—' },
    { label: 'مجمع الإهلاك الافتتاحي', value: line.accumulatedDepreciation != null ? formatNumber(line.accumulatedDepreciation) : '—' },
    { label: 'مجمع الهبوط الافتتاحي', value: line.accumulatedImpairment != null ? formatNumber(line.accumulatedImpairment) : '—' },
    { label: 'القيمة المتبقية (بالعملة الأساسية)', value: line.residualValueBaseAmount != null ? <MoneyDisplay value={line.residualValueBaseAmount} currency={baseCurrencyCode} /> : '—' },
    { label: 'ملاحظات السطر', value: line.notes ?? '—' },
  ];

  return (
    <Dialog open onClose={onClose} title={`تفاصيل السطر ${line.lineNumber}`}>
      <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
        {items.map((item) => (
          <div key={item.label} className="flex flex-col gap-1">
            <span className="text-label-sm text-[var(--color-on-surface-variant)]">{item.label}</span>
            <span className="text-body-sm text-[var(--color-on-surface)]">{item.value}</span>
          </div>
        ))}
      </div>
    </Dialog>
  );
}

/** Compact controls in the inline entry row follow the table's compact density. */
const compactSelectClass = 'h-[var(--density-compact-control-height)] py-1.5';

/** A labelled control inside one inline entry-row cell (DEP-042). */
function CellField({ label, children }: { label: string; children: ReactNode }) {
  return (
    <div className="flex flex-col gap-1">
      <span className="text-label-sm text-[var(--color-on-surface-variant)]">{label}</span>
      {children}
    </div>
  );
}

export function RegistrationDetailPage() {
  const { id } = useParams<{ id: string }>();
  const [searchParams] = useSearchParams();
  const navigate = useNavigate();
  const assetOperationId = Number(id);

  const [linePage, setLinePage] = useState(1);
  const [linePageSize] = useState(10);
  const { data, isLoading, error, refetch } = useRegistrationDetail(assetOperationId, linePage, linePageSize);
  const registration = data?.registration;

  const canCreate = usePermission('Assets.Registrations.Create');
  const [editHeaderOpen, setEditHeaderOpen] = useState(false);

  const [line, setLine] = useState({ ...emptyLine });
  const [selectedReceiptId, setSelectedReceiptId] = useState('');
  const [selectedReceiptLineId, setSelectedReceiptLineId] = useState('');
  const [selectedCountId, setSelectedCountId] = useState('');
  const [selectedCountLineId, setSelectedCountLineId] = useState('');
  const [selectedCountLine, setSelectedCountLine] = useState<CountLineResponse | null>(null);
  const [assetQuery, setAssetQuery] = useState('');
  const [receiptQuery, setReceiptQuery] = useState('');
  const [countQuery, setCountQuery] = useState('');
  const [partyQuery, setPartyQuery] = useState('');
  const [touched, setTouched] = useState(false);
  // DEP-040: registration is always recorded in the active base currency (code only).
  const { data: currencies } = useCurrenciesList(true);
  const baseCurrencyCode = (currencies ?? []).find((c) => c.isBase)?.code ?? '';

  const { data: assets, isLoading: assetsLoading } = useAssetsList({
    status: 'Draft',
    search: assetQuery || undefined,
    pageNumber: 1,
    pageSize: 20,
  });
  const { data: groups } = useAssetGroupsList();
  const { data: completedReceipts } = useReceiptsList({
    status: 'Completed',
    search: receiptQuery || undefined,
    pageNumber: 1,
    pageSize: 20,
  });
  const { data: completedCounts } = useCountsList({
    status: 'Completed',
    search: countQuery || undefined,
    pageNumber: 1,
    pageSize: 20,
  });
  const { data: parties } = usePartiesList({ q: partyQuery || undefined, isActive: true });
  const addLine = useAddRegistrationLine(assetOperationId);
  const [successMessage, setSuccessMessage] = useState('');
  const [detailLine, setDetailLine] = useState<AssetRegistrationLineResponse | null>(null);

  const set = (field: keyof typeof line, value: string) => setLine((prev) => ({ ...prev, [field]: value }));

  const sourceType = registration?.sourceType ?? 'Direct';
  const isDirect = sourceType === 'Direct';
  const isOpening = sourceType === 'OpeningBalance';
  const isReceiptSource = sourceType === 'Receipt';
  const isCountSource = sourceType === 'Count';
  const acquisitionType = line.acquisitionType;
  const isPurchase = acquisitionType === 'Purchase';
  const purchaseFromReceipt = isPurchase && isReceiptSource;
  const purchaseFromHeader = isPurchase && !isReceiptSource;
  const presetAssetId = searchParams.get('assetId');
  const effectiveAssetId = (isDirect || isOpening) && presetAssetId && !line.assetId ? presetAssetId : line.assetId;
  const presetNotice =
    (isDirect || isOpening) && presetAssetId
      ? 'تم تحديد الأصل من بطاقة الموجود — اختره من القائمة لإضافته كسطر.'
      : undefined;

  useEffect(() => {
    if (!successMessage) return;
    const timer = setTimeout(() => setSuccessMessage(''), 3000);
    return () => clearTimeout(timer);
  }, [successMessage]);

  // DEP-042: purchase facts shown read-only come from the selected receipt line / registration header.
  const selectedReceipt = (completedReceipts?.items ?? []).find((r) => String(r.assetOperationId) === selectedReceiptId);
  const derivedPurchase = {
    party:
      selectedReceipt?.supplierPartyName
      ?? registration?.sourcePartyName
      ?? (registration?.sourcePartyId ? `#${registration.sourcePartyId}` : '—'),
    document: registration?.documentNumber ?? selectedReceipt?.operationNumber ?? '—',
    date: selectedReceipt?.operationDate ?? registration?.operationDate,
  };

  const acquisitionDateLabel = acquisitionType === 'OpeningBalance' ? 'تاريخ التقييم الافتتاحي' : 'تاريخ التقييم';
  const documentLabel = isPurchase
    ? 'رقم مستند السطر'
    : acquisitionType === 'Transfer'
      ? 'رقم مستند النقل'
      : acquisitionType === 'Grant'
        ? 'رقم مستند المنحة'
        : acquisitionType === 'Inherited'
          ? 'رقم وثيقة التوريث'
          : acquisitionType === 'OpeningBalance'
            ? 'مرجع الرصيد الافتتاحي'
            : 'رقم المستند';
  const partyLabel =
    acquisitionType === 'Transfer'
      ? 'الجهة الناقلة'
      : acquisitionType === 'Grant'
        ? 'الجهة المانحة'
        : acquisitionType === 'Inherited'
          ? 'الجهة المورِّثة'
          : 'الطرف / الجهة';
  const showParty = ['Transfer', 'Grant', 'Inherited', 'OpeningBalance'].includes(acquisitionType);

  const onAddLine = async () => {
    setTouched(true);

    const amountError = purchaseFromHeader
      ? !line.purchaseCost || Number(line.purchaseCost) <= 0
        ? 'تكلفة الشراء مطلوبة ويجب أن تكون أكبر من صفر'
        : undefined
      : isPurchase
        ? undefined
        : !line.measurementAmount || Number(line.measurementAmount) <= 0
          ? 'مبلغ التقييم مطلوب ويجب أن يكون أكبر من صفر'
          : undefined;
    const sourceError = isReceiptSource && !selectedReceiptLineId ? 'سطر الاستلام مطلوب' : undefined;
    const countError = isCountSource && !selectedCountLineId ? 'سطر الجرد مطلوب' : undefined;
    const countAssetGroupError =
      isCountSource && selectedCountLine && !selectedCountLine.assetId && !line.assetGroupId
        ? 'مجموعة الأصول مطلوبة لإنشاء بطاقة الموجود غير المسجَّل'
        : undefined;
    const assetError =
      (isDirect || isOpening) && !effectiveAssetId ? 'الأصل مطلوب' : undefined;
    if (amountError || sourceError || countError || countAssetGroupError || assetError) return;

    const success = await addLine.mutateAsync({
      assetId: isReceiptSource
        ? undefined
        : isCountSource
          ? selectedCountLine?.assetId ?? undefined
          : line.assetId
            ? Number(line.assetId)
            : undefined,
      assetGroupId:
        isCountSource && selectedCountLine && !selectedCountLine.assetId && line.assetGroupId
          ? Number(line.assetGroupId)
          : undefined,
      sourceAssetReceiptLineId: isReceiptSource ? Number(selectedReceiptLineId) : undefined,
      sourceCountLineId: isCountSource ? Number(selectedCountLineId) : undefined,
      acquisitionType: line.acquisitionType,
      // DEP-040: currency/rate not sent; backend enforces base currency.
      // DEP-042: purchase receipt facts are derived on the server (values sent but ignored).
      purchaseCost:
        purchaseFromHeader && line.purchaseCost ? Number(line.purchaseCost) : undefined,
      additionalCosts: 0,
      measurementAmount:
        !isPurchase && line.measurementAmount ? Number(line.measurementAmount) : undefined,
      residualValueBaseAmount: line.residualValueBaseAmount
        ? Number(line.residualValueBaseAmount)
        : undefined,
      sourcePartyId: !isPurchase && line.sourcePartyId ? Number(line.sourcePartyId) : undefined,
      documentNumber: !isPurchase && line.documentNumber.trim() ? line.documentNumber.trim() : undefined,
      acquisitionDate:
        !isPurchase && line.acquisitionDate ? `${line.acquisitionDate}T00:00:00Z` : undefined,
      availableForUseDate: line.availableForUseDate
        ? `${line.availableForUseDate}T00:00:00Z`
        : undefined,
      accumulatedDepreciation:
        isOpening && line.accumulatedDepreciation ? Number(line.accumulatedDepreciation) : undefined,
      accumulatedImpairment:
        isOpening && line.accumulatedImpairment ? Number(line.accumulatedImpairment) : undefined,
      notes: line.notes.trim() || undefined,
    });

    if (success) {
      setLine((prev) => ({ ...emptyLine, acquisitionType: prev.acquisitionType }));
      setSelectedReceiptLineId('');
      setSelectedCountLineId('');
      setSelectedCountLine(null);
      setTouched(false);
      setSuccessMessage('تمت إضافة السطر بنجاح.');
      refetch();
    }
  };

  const lineErrors = fieldErrorsFrom(addLine.error);
  const amountError = purchaseFromHeader
    ? !line.purchaseCost || Number(line.purchaseCost) <= 0
      ? 'تكلفة الشراء مطلوبة ويجب أن تكون أكبر من صفر'
      : undefined
    : isPurchase
      ? undefined
      : !line.measurementAmount || Number(line.measurementAmount) <= 0
        ? 'مبلغ التقييم مطلوب ويجب أن يكون أكبر من صفر'
        : undefined;
  const assetError =
    (isDirect || isOpening) && !effectiveAssetId ? 'الأصل مطلوب' : undefined;
  const sourceLineError =
    touched && ((isReceiptSource && !selectedReceiptLineId) || (isCountSource && !selectedCountLineId))
      ? 'سطر المصدر مطلوب'
      : undefined;
  const countGroupError =
    touched && isCountSource && selectedCountLine && !selectedCountLine.assetId && !line.assetGroupId
      ? 'مجموعة الأصول مطلوبة لإنشاء بطاقة الموجود غير المسجَّل'
      : undefined;

  const submitOnEnter = (e: ReactKeyboardEvent<HTMLInputElement>) => {
    if (e.key === 'Enter') {
      e.preventDefault();
      void onAddLine();
    }
  };

  // DEP-042: columns adapt to the selected acquisition type.
  const lineColumns: DataGridColumn<AssetRegistrationLineResponse>[] = [
    { id: 'lineNumber', accessorKey: 'lineNumber', header: 'رقم السطر', width: 90, align: 'center' },
    {
      id: 'assetCode',
      accessorKey: 'assetCode',
      header: 'الأصل',
      cell: (row) => (
        <button
          type="button"
          onClick={() => navigate(`/assets/${row.assetId}`)}
          className="cursor-pointer border-none bg-transparent p-0 text-[var(--color-link)] underline-offset-4 hover:underline"
        >
          {row.assetCode ?? `الأصل #${row.assetId}`}
        </button>
      ),
    },
    {
      id: 'source',
      header: 'المصدر',
      width: 110,
      cell: (row) =>
        row.sourceAssetReceiptLineId ? 'من استلام' : row.sourceCountLineId ? 'من جرد' : '—',
    },
    {
      id: 'acquisitionType',
      accessorKey: 'acquisitionType',
      header: 'نوع الاقتناء',
      cell: (row) => labelFor(acquisitionTypeLabels, row.acquisitionType),
    },
    ...(isPurchase
      ? [
          {
            id: 'purchaseCost',
            header: 'تكلفة الشراء',
            align: 'right' as const,
            width: 140,
            cell: (row: AssetRegistrationLineResponse) =>
              row.purchaseCost != null ? (
                <MoneyDisplay value={row.purchaseCost} currency={baseCurrencyCode} />
              ) : (
                '—'
              ),
          },
          {
            id: 'additionalCosts',
            header: 'تكاليف إضافية',
            align: 'right' as const,
            width: 140,
            cell: (row: AssetRegistrationLineResponse) => (
              <MoneyDisplay value={row.additionalCosts} currency={baseCurrencyCode} />
            ),
          },
        ]
      : [
          {
            id: 'measurementAmount',
            header: 'مبلغ التقييم',
            align: 'right' as const,
            width: 140,
            cell: (row: AssetRegistrationLineResponse) =>
              row.measurementAmount != null ? (
                <MoneyDisplay value={row.measurementAmount} currency={baseCurrencyCode} />
              ) : (
                '—'
              ),
          },
        ]),
    {
      id: 'acquisitionDate',
      header: isPurchase ? 'تاريخ الاقتناء' : acquisitionDateLabel,
      cell: (row) => (row.acquisitionDate ? formatDate(row.acquisitionDate) : '—'),
    },
    ...(isPurchase || showParty
      ? [
          {
            id: 'sourceParty',
            header: isPurchase ? 'المورد / الجهة' : partyLabel,
            cell: (row: AssetRegistrationLineResponse) =>
              row.sourcePartyId != null ? `#${row.sourcePartyId}` : '—',
          },
        ]
      : []),
    {
      id: 'documentNumber',
      header: documentLabel,
      cell: (row) => row.documentNumber ?? '—',
    },
    ...(acquisitionType === 'Inherited' || acquisitionType === 'SelfConstructed'
      ? [
          {
            id: 'availableForUseDate',
            header: 'تاريخ الجاهزية للاستخدام',
            cell: (row: AssetRegistrationLineResponse) =>
              row.availableForUseDate ? formatDate(row.availableForUseDate) : '—',
          },
        ]
      : []),
    ...(isOpening
      ? [
          {
            id: 'accumulatedDepreciation',
            header: 'مجمع الإهلاك الافتتاحي',
            align: 'right' as const,
            cell: (row: AssetRegistrationLineResponse) =>
              row.accumulatedDepreciation != null ? formatNumber(row.accumulatedDepreciation) : '—',
          },
          {
            id: 'accumulatedImpairment',
            header: 'مجمع الهبوط الافتتاحي',
            align: 'right' as const,
            cell: (row: AssetRegistrationLineResponse) =>
              row.accumulatedImpairment != null ? formatNumber(row.accumulatedImpairment) : '—',
          },
        ]
      : []),
    {
      id: 'residualValueBaseAmount',
      header: 'القيمة المتبقية (بالعملة الأساسية)',
      align: 'right' as const,
      cell: (row) =>
        row.residualValueBaseAmount != null ? (
          <MoneyDisplay value={row.residualValueBaseAmount} currency={baseCurrencyCode} />
        ) : (
          '—'
        ),
    },
    { id: 'notes', header: 'ملاحظات السطر', cell: (row) => row.notes ?? '—' },
    {
      id: 'recognizedCost',
      header: 'التكلفة المعترف بها (بالعملة الأساسية)',
      align: 'right' as const,
      width: 190,
      cell: (row) =>
        row.recognizedCost != null ? (
          <MoneyDisplay value={row.recognizedCost} currency={baseCurrencyCode} />
        ) : (
          '—'
        ),
    },
    {
      id: 'details',
      header: 'التفاصيل',
      align: 'center' as const,
      width: 90,
      cell: (row) => (
        <Button variant="ghost" size="xs" onClick={() => setDetailLine(row)}>
          عرض
        </Button>
      ),
    },
  ];

  /** Inline entry row cells, keyed by column id (DEP-042). */
  const entryCells: Record<string, ReactNode> = {
    lineNumber: <span className="text-body-sm text-[var(--color-on-surface-variant)]">جديد</span>,
    assetCode: (
      <div className="flex flex-col gap-2">
        {isDirect || isOpening ? (
          <Combobox
            ariaLabel="الأصل (مسودات)"
            size="compact"
            value={effectiveAssetId}
            onChange={(value) => set('assetId', value)}
            onQueryChange={setAssetQuery}
            options={(assets?.items ?? []).map((asset) => ({
              value: String(asset.id),
              label: `${asset.code} — ${asset.name}`,
            }))}
            placeholder="اختر الأصل"
            searchPlaceholder="ابحث بالكود أو الاسم"
            emptyMessage="لا توجد أصول مسودة مطابقة"
            loading={assetsLoading}
            error={lineErrors.assetId ?? assetError}
            required
          />
        ) : selectedReceiptId ? (
          <ReceiptLineSelect
            receiptId={Number(selectedReceiptId)}
            value={selectedReceiptLineId}
            onSelect={(value) => setSelectedReceiptLineId(value)}
            error={lineErrors.sourceAssetReceiptLineId ?? sourceLineError}
          />
        ) : selectedCountId ? (
          <CountLineSelect
            countId={Number(selectedCountId)}
            value={selectedCountLineId}
            onSelect={(value, selected) => {
              setSelectedCountLineId(value);
              setSelectedCountLine(selected);
            }}
            error={lineErrors.sourceCountLineId ?? sourceLineError}
          />
        ) : (
          <span className="text-body-sm text-[var(--color-on-surface-variant)]">اختر المصدر أولاً</span>
        )}
        {isCountSource && selectedCountLine && !selectedCountLine.assetId ? (
          <>
            <CellField label="مجموعة الأصول">
              <Combobox
                ariaLabel="مجموعة الأصول"
                size="compact"
                value={line.assetGroupId}
                onChange={(value) => set('assetGroupId', value)}
                options={(groups ?? []).map((group) => ({
                  value: String(group.id),
                  label: `${group.code} — ${group.name}`,
                }))}
                placeholder="اختر المجموعة"
                searchPlaceholder="ابحث بالكود أو الاسم"
                emptyMessage="لا توجد مجموعات أصول مطابقة"
                error={lineErrors.assetGroupId ?? countGroupError}
                required
              />
            </CellField>
            <CellField label="الوصف (من الجرد)">
              <Input aria-label="الوصف (من الجرد)" size="compact" value={selectedCountLine.unregisteredDescription ?? ''} disabled readOnly />
            </CellField>
            <CellField label="الرقم المرصود (من الجرد)">
              <Input aria-label="الرقم المرصود (من الجرد)" size="compact" value={selectedCountLine.observedSerialNumber ?? ''} disabled readOnly />
            </CellField>
          </>
        ) : null}
      </div>
    ),
    source: isReceiptSource ? (
      <Combobox
        ariaLabel="إيصال الاستلام"
        size="compact"
        value={selectedReceiptId}
        onChange={(next) => {
          setSelectedReceiptId(next);
          setSelectedReceiptLineId('');
        }}
        onQueryChange={setReceiptQuery}
        options={(completedReceipts?.items ?? []).map((r) => ({
          value: String(r.assetOperationId),
          label: `${r.operationNumber} — ${formatDate(r.operationDate)}`,
        }))}
        placeholder="اختر الإيصال"
        searchPlaceholder="ابحث برقم الإيصال"
        emptyMessage="لا توجد إيصالات مكتملة مطابقة"
        error={lineErrors.sourceAssetReceiptLineId}
        required
      />
    ) : isCountSource ? (
      <Combobox
        ariaLabel="الجرد"
        size="compact"
        value={selectedCountId}
        onChange={(next) => {
          setSelectedCountId(next);
          setSelectedCountLineId('');
          setSelectedCountLine(null);
        }}
        onQueryChange={setCountQuery}
        options={(completedCounts?.items ?? []).map((c) => ({
          value: String(c.assetOperationId),
          label: `${c.operationNumber} — ${formatDate(c.operationDate)}`,
        }))}
        placeholder="اختر الجرد"
        searchPlaceholder="ابحث برقم الجرد"
        emptyMessage="لا توجد جرود مكتملة مطابقة"
        error={lineErrors.sourceCountLineId}
        required
      />
    ) : (
      <span className="text-body-sm text-[var(--color-on-surface-variant)]">
        {labelFor(registrationSourceLabels, sourceType)}
      </span>
    ),
    acquisitionType: (
      <Select
        aria-label="نوع الاقتناء"
        className={compactSelectClass}
        value={line.acquisitionType}
        onChange={(event) => set('acquisitionType', event.target.value)}
        options={optionsFor(acquisitionTypeLabels)}
        error={lineErrors.acquisitionType}
        required
      />
    ),
    purchaseCost: purchaseFromHeader ? (
      <Input
        aria-label="تكلفة الشراء"
        size="compact"
        type="number"
        step="0.01"
        value={line.purchaseCost}
        onChange={(event) => set('purchaseCost', event.target.value)}
        onKeyDown={submitOnEnter}
        error={lineErrors.purchaseCost ?? (touched ? amountError : undefined)}
        required
      />
    ) : (
      <span className="text-body-sm text-[var(--color-on-surface-variant)]">تُشتق من الاستلام</span>
    ),
    additionalCosts: (
      <span className="text-body-sm text-[var(--color-on-surface-variant)]">تُشتق من العملية</span>
    ),
    measurementAmount: (
      <Input
        aria-label="مبلغ التقييم"
        size="compact"
        type="number"
        step="0.01"
        value={line.measurementAmount}
        onChange={(event) => set('measurementAmount', event.target.value)}
        onKeyDown={submitOnEnter}
        error={lineErrors.measurementAmount ?? (touched ? amountError : undefined)}
        required
      />
    ),
    acquisitionDate: isPurchase ? (
      <span className="text-body-sm text-[var(--color-on-surface-variant)]">
        {derivedPurchase.date ? formatDate(derivedPurchase.date) : '—'}
      </span>
    ) : (
      <Input
        aria-label={acquisitionDateLabel}
        size="compact"
        type="date"
        value={line.acquisitionDate}
        onChange={(event) => set('acquisitionDate', event.target.value)}
        error={lineErrors.acquisitionDate}
      />
    ),
    sourceParty: isPurchase ? (
      <span className="text-body-sm text-[var(--color-on-surface-variant)]">{derivedPurchase.party}</span>
    ) : (
      <Combobox
        ariaLabel={partyLabel}
        size="compact"
        value={line.sourcePartyId}
        onChange={(value) => set('sourcePartyId', value)}
        onQueryChange={setPartyQuery}
        options={(parties ?? []).map((party) => ({
          value: String(party.id),
          label: `${party.partyCode} — ${party.nameAr}`,
        }))}
        placeholder="بدون طرف"
        searchPlaceholder="ابحث بالكود أو الاسم"
        emptyMessage="لا يوجد طرف مطابق"
        error={lineErrors.sourcePartyId}
      />
    ),
    documentNumber: isPurchase ? (
      <span className="text-body-sm text-[var(--color-on-surface-variant)]">{derivedPurchase.document}</span>
    ) : (
      <Input
        aria-label={documentLabel}
        size="compact"
        value={line.documentNumber}
        onChange={(event) => set('documentNumber', event.target.value)}
        error={lineErrors.documentNumber}
      />
    ),
    availableForUseDate: (
      <Input
        aria-label="تاريخ الجاهزية للاستخدام"
        size="compact"
        type="date"
        value={line.availableForUseDate}
        onChange={(event) => set('availableForUseDate', event.target.value)}
        error={lineErrors.availableForUseDate}
      />
    ),
    accumulatedDepreciation: (
      <Input
        aria-label="مجمع الإهلاك الافتتاحي"
        size="compact"
        type="number"
        step="0.01"
        value={line.accumulatedDepreciation}
        onChange={(event) => set('accumulatedDepreciation', event.target.value)}
        error={lineErrors.accumulatedDepreciation}
      />
    ),
    accumulatedImpairment: (
      <Input
        aria-label="مجمع الهبوط الافتتاحي"
        size="compact"
        type="number"
        step="0.01"
        value={line.accumulatedImpairment}
        onChange={(event) => set('accumulatedImpairment', event.target.value)}
        error={lineErrors.accumulatedImpairment}
      />
    ),
    residualValueBaseAmount: (
      <Input
        aria-label="القيمة المتبقية (بالعملة الأساسية)"
        size="compact"
        type="number"
        step="0.01"
        value={line.residualValueBaseAmount}
        onChange={(event) => set('residualValueBaseAmount', event.target.value)}
        error={lineErrors.residualValueBaseAmount}
      />
    ),
    notes: (
      <Input
        aria-label="ملاحظات السطر"
        size="compact"
        value={line.notes}
        onChange={(event) => set('notes', event.target.value)}
        onKeyDown={submitOnEnter}
        error={lineErrors.notes}
      />
    ),
    recognizedCost: <span className="text-body-sm text-[var(--color-on-surface-variant)]">—</span>,
    details: (
      <Button type="button" variant="primary" size="xs" loading={addLine.isPending} onClick={() => void onAddLine()}>
        إضافة السطر
      </Button>
    ),
  };

  const addLineRow = canCreate && registration?.status === 'Draft' ? (
    <>
      <tr className="border-t-2 border-t-[var(--color-primary)] bg-[color-mix(in_srgb,var(--color-primary-container)_8%,transparent)]">
        {lineColumns.map((col) => (
          <td key={col.id} className="px-3 py-2 align-top">
            {entryCells[col.id ?? ''] ?? '—'}
          </td>
        ))}
      </tr>
      {presetNotice || (amountError && touched) || addLine.error || successMessage ? (
        <tr>
          <td colSpan={lineColumns.length} className="px-3 py-2">
            <div className="flex flex-col gap-2">
              {presetNotice ? <Alert variant="info">{presetNotice}</Alert> : null}
              {amountError && touched ? <Alert variant="error" role="alert">{amountError}</Alert> : null}
              {addLine.error ? <Alert variant="error" role="alert">{getQueryErrorMessage(addLine.error)}</Alert> : null}
              {successMessage ? <Alert variant="success">{successMessage}</Alert> : null}
            </div>
          </td>
        </tr>
      ) : null}
    </>
  ) : undefined;

  if (isLoading && !data) return <Page title="تفاصيل تسجيل الأصل" loading>{null}</Page>;
  if (error || !data) {
    return (
      <Page title="تفاصيل تسجيل الأصل">
        <p role="alert" className="text-body-md text-[var(--color-error)]">
          {error ? getQueryErrorMessage(error) : 'لم يتم العثور على عملية التسجيل.'}
        </p>
      </Page>
    );
  }

  const r = registration!;

  return (
    <OperationDetailShell
      title={`تسجيل أصل #${assetOperationId}`}
      operationNumber={r.operationNumber}
      status={r.status}
      source={labelFor(registrationSourceLabels, r.sourceType)}
      operationDate={r.operationDate}
      executedAt={r.executedAt}
      cancelledAt={r.cancelledAt}
      createdBy={r.createdBy}
      onExecute={undefined}
      onEditHeader={canCreate && r.status === 'Draft' ? () => setEditHeaderOpen(true) : undefined}
      error={undefined}
      tabs={[
        {
          key: 'general',
          label: 'عام',
          content: (
            <div className="flex flex-col gap-4">
              <Card padding="none">
                <CardHeader>
                  <CardTitle>بيانات التسجيل</CardTitle>
                </CardHeader>
                <CardContent className="p-4">
                  <div className="grid grid-cols-1 gap-4 text-body-sm sm:grid-cols-2 lg:grid-cols-4">
                    <div><p className="text-[var(--color-on-surface-variant)]">رقم العملية</p><p>{r.operationNumber}</p></div>
                    <div><p className="text-[var(--color-on-surface-variant)]">المصدر</p><p>{labelFor(registrationSourceLabels, r.sourceType)}</p></div>
                    <div><p className="text-[var(--color-on-surface-variant)]">تاريخ العملية</p><p>{formatDate(r.operationDate)}</p></div>
                    <div><p className="text-[var(--color-on-surface-variant)]">الحساب المقابل</p><p>{r.counterAccountId}</p></div>
                    <div><p className="text-[var(--color-on-surface-variant)]">رقم المستند</p><p>{r.documentNumber ?? '—'}</p></div>
                    <div><p className="text-[var(--color-on-surface-variant)]">الطرف / الجهة</p><p>{r.sourcePartyName ?? (r.sourcePartyId ? `#${r.sourcePartyId}` : '—')}</p></div>
                    <div><p className="text-[var(--color-on-surface-variant)]">عدد السطور</p><p>{formatNumber(data.totalLineCount)}</p></div>
                    <div className="sm:col-span-2"><p className="text-[var(--color-on-surface-variant)]">ملاحظات</p><p>{r.notes ?? '—'}</p></div>
                  </div>
                </CardContent>
              </Card>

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
                    footerRow={addLineRow}
                    pagination={{ pageIndex: linePage - 1, pageSize: linePageSize }}
                    totalItems={data.totalLineCount}
                    onPageChange={(pageIndex) => setLinePage(pageIndex + 1)}
                    columns={lineColumns}
                  />
                </CardContent>
              </Card>
            </div>
          ),
        },
        {
          key: 'audit',
          label: 'سجل التدقيق',
          content: (
            <Card padding="none">
              <CardContent className="p-4">
                <div className="grid grid-cols-1 gap-4 text-body-sm sm:grid-cols-2">
                  <div><p className="text-[var(--color-on-surface-variant)]">أنشئ بواسطة</p><p>{r.createdBy ?? '—'}</p></div>
                  <div><p className="text-[var(--color-on-surface-variant)]">تاريخ الإنشاء</p><p>{r.createdAt ? formatDateTime(r.createdAt) : '—'}</p></div>
                  <div><p className="text-[var(--color-on-surface-variant)]">آخر تعديل بواسطة</p><p>{r.lastModifiedBy ?? '—'}</p></div>
                  <div><p className="text-[var(--color-on-surface-variant)]">تاريخ آخر تعديل</p><p>{r.lastModifiedAt ? formatDateTime(r.lastModifiedAt) : '—'}</p></div>
                </div>
              </CardContent>
            </Card>
          ),
        },
      ]}
    >
      {detailLine && (
        <LineDetailDialog
          line={detailLine}
          baseCurrencyCode={baseCurrencyCode}
          onClose={() => setDetailLine(null)}
        />
      )}

      {editHeaderOpen && (
        <HeaderEditDialog
          assetOperationId={assetOperationId}
          operationDate={r.operationDate}
          sourceType={r.sourceType}
          counterAccountId={r.counterAccountId}
          documentNumber={r.documentNumber}
          notes={r.notes}
          rowVersion={r.rowVersion}
          lineCount={data.totalLineCount}
          onClose={() => setEditHeaderOpen(false)}
          onSaved={() => refetch()}
        />
      )}
    </OperationDetailShell>
  );
}

