import {
  useEffect,
  useState,
  type FormEvent,
  type KeyboardEvent as ReactKeyboardEvent,
  type ReactNode,
} from 'react';
import { useNavigate, useParams, useSearchParams } from 'react-router-dom';
import { Button } from '@/components/ui/Button';
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/Card';
import { DataGrid, type DataGridColumn } from '@/components/ui/DataGrid';
import { DatePicker } from '@/components/ui/DatePicker';
import { Dialog } from '@/components/ui/Dialog';
import { Input } from '@/components/ui/Input';
import { Page } from '@/components/ui/Page';
import { Select } from '@/components/ui/Select';
import { Textarea } from '@/components/ui/Textarea';
import { Combobox } from '@/components/ui/Combobox';
import { Alert, MoneyDisplay } from '@/components/ui';
import { usePermission } from '@/shared/hooks/usePermission';
import { getQueryErrorMessage } from '@/shared/api/query-error';
import { formatDate, formatDateTime, formatNumber } from '@/shared/utils/formatters';
import { ACCOUNT_CODES } from '@/shared/constants/accounts';
import { useAssetsList } from '../../assets/hooks/useAssets';
import { useAssetGroupsList } from '../../asset-groups/hooks/useAssetGroups';
import { useAccountsList } from '@/features/accounting/hooks/useAccountsList';
import { useCurrenciesList } from '@/features/financial-settings/hooks/useCurrencies';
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
  AddRegistrationLineRequest,
  AssetReceiptLineResponse,
  AssetRegistrationLineResponse,
  CountLineResponse,
} from '../../operations/shared/types';
import {
  useAddRegistrationLine,
  useRegistrationDetail,
  useUpdateRegistration,
} from '../hooks/useRegistrations';

const LINE_PAGE_SIZE = 10;
const LOOKUP_PAGE_SIZE = 20;
const SOURCE_LINE_PAGE_SIZE = 200;

const emptyLine = {
  assetId: '',
  assetGroupId: '',
  acquisitionType: 'Purchase',
  acquisitionDate: '',
  sourcePartyId: '',
  documentNumber: '',
  unitPrice: '',
  quantity: '',
  measurementAmount: '',
  accumulatedDepreciation: '0',
  accumulatedImpairment: '0',
  residualValueBaseAmount: '',
  availableForUseDate: '',
  notes: '',
};

/** The API accepts `yyyy-MM-dd` from the date inputs and expects an instant. */
function toIsoDate(value: string): string | undefined {
  return value ? `${value}T00:00:00Z` : undefined;
}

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
  const openingAccount = (accounts ?? []).find(
    (account) => account.code === ACCOUNT_CODES.GOVERNMENT_CONTRIBUTION,
  );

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

  const operationDateError = touched && !form.operationDate ? 'تاريخ العملية مطلوب' : undefined;
  const counterAccountError =
    touched && !form.counterAccountId ? 'الحساب المقابل مطلوب لعملية التسجيل' : undefined;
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
            onChange={(event) => {
              const next = event.target.value;
              set('sourceType', next);
              if (next === 'OpeningBalance' && openingAccount) {
                set('counterAccountId', String(openingAccount.id));
              } else if (next !== 'OpeningBalance') {
                set('counterAccountId', '');
              }
            }}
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
        <Combobox
          label="الحساب المقابل"
          value={form.counterAccountId}
          onChange={(value) => set('counterAccountId', value)}
          placeholder="اختر الحساب..."
          searchPlaceholder="بحث برقم أو اسم الحساب..."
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
        <Textarea
          label="ملاحظات"
          value={form.notes}
          onChange={(event) => set('notes', event.target.value)}
          error={errors.notes}
          rows={3}
          className="md:col-span-2"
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
  const { data } = useReceiptDetail(receiptId, 1, SOURCE_LINE_PAGE_SIZE);
  const lines = (data?.lines ?? []).filter((line) => line.inspectionStatus === 'Accepted');

  return (
    <Select
      aria-label="سطر الاستلام"
      label="سطر الاستلام"
      value={value}
      onChange={(event) => {
        const selected = lines.find((line) => String(line.id) === event.target.value) ?? null;
        onSelect(event.target.value, selected);
      }}
      options={[
        { value: '', label: 'اختر سطر الاستلام' },
        ...lines.map((line) => ({
          value: String(line.id),
          label: `سطر ${line.lineNumber} — ${line.description}${
            line.registeredByOperationId != null
              ? ` (محجوز: ${line.registeredByOperationNumber})`
              : ''
          }`,
          disabled: line.registeredByOperationId != null,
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
  const { data, isLoading } = useCountLines(countId, {
    page: 1,
    pageSize: SOURCE_LINE_PAGE_SIZE,
  });
  const lines = data?.items ?? [];

  return (
    <Select
      aria-label="سطر الجرد"
      label="سطر الجرد"
      value={value}
      onChange={(event) => {
        const selected = lines.find((line) => String(line.id) === event.target.value) ?? null;
        onSelect(event.target.value, selected);
      }}
      loading={isLoading}
      options={[
        { value: '', label: 'اختر سطر الجرد' },
        ...lines.map((line) => {
          const claimed = line.assetRegistrationOperationId != null;
          const label = line.assetId
            ? `سطر ${line.lineNumber} — ${line.assetCode ?? `#${line.assetId}`}`
            : `سطر ${line.lineNumber} — ${
                line.unregisteredDescription ?? 'موجود غير مسجَّل'
              }`;
          return {
            value: String(line.id),
            label: claimed ? `${label} (محجوز)` : label,
            disabled: claimed,
          };
        }),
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
    {
      label: 'المصدر',
      value: line.sourceAssetReceiptLineId
        ? 'من استلام'
        : line.sourceCountLineId
          ? 'من جرد'
          : '—',
    },
    { label: 'نوع الاقتناء', value: labelFor(acquisitionTypeLabels, line.acquisitionType) },
    {
      label: 'سعر الوحدة',
      value:
        line.unitPrice != null ? (
          <MoneyDisplay value={line.unitPrice} currency={baseCurrencyCode} />
        ) : (
          '—'
        ),
    },
    { label: 'الكمية', value: line.quantity },
    {
      label: 'التكلفة المحتسبة',
      value:
        line.purchaseCost != null ? (
          <MoneyDisplay value={line.purchaseCost} currency={baseCurrencyCode} />
        ) : (
          '—'
        ),
    },
    {
      label: 'تكاليف إضافية',
      value: <MoneyDisplay value={line.additionalCosts} currency={baseCurrencyCode} />,
    },
    {
      label: 'مبلغ التقييم',
      value:
        line.measurementAmount != null ? (
          <MoneyDisplay value={line.measurementAmount} currency={baseCurrencyCode} />
        ) : (
          '—'
        ),
    },
    {
      label: 'التكلفة المعترف بها (بالعملة الأساسية)',
      value:
        line.recognizedCost != null ? (
          <MoneyDisplay value={line.recognizedCost} currency={baseCurrencyCode} />
        ) : (
          '—'
        ),
    },
    { label: 'تاريخ الاقتناء', value: line.acquisitionDate ? formatDate(line.acquisitionDate) : '—' },
    { label: 'الطرف / الجهة', value: line.sourcePartyId != null ? `#${line.sourcePartyId}` : '—' },
    { label: 'رقم المستند', value: line.documentNumber ?? '—' },
    {
      label: 'تاريخ الجاهزية للاستخدام',
      value: line.availableForUseDate ? formatDate(line.availableForUseDate) : '—',
    },
    {
      label: 'مجمع الإهلاك الافتتاحي',
      value:
        line.accumulatedDepreciation != null
          ? formatNumber(line.accumulatedDepreciation)
          : '—',
    },
    {
      label: 'مجمع الهبوط الافتتاحي',
      value:
        line.accumulatedImpairment != null ? formatNumber(line.accumulatedImpairment) : '—',
    },
    {
      label: 'القيمة المتبقية',
      value:
        line.residualValueBaseAmount != null ? (
          <MoneyDisplay value={line.residualValueBaseAmount} currency={baseCurrencyCode} />
        ) : (
          '—'
        ),
    },
    { label: 'ملاحظات', value: line.notes ?? '—' },
  ];

  return (
    <Dialog open onClose={onClose} title={`تفاصيل السطر ${line.lineNumber}`}>
      <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
        {items.map((item) => (
          <div key={item.label} className="flex flex-col gap-1">
            <span className="text-label-sm text-[var(--color-on-surface-variant)]">
              {item.label}
            </span>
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
  const presetAssetId = searchParams.get('assetId');

  const [linePage, setLinePage] = useState(1);
  const { data, isLoading, error, refetch } = useRegistrationDetail(
    assetOperationId,
    linePage,
    LINE_PAGE_SIZE,
  );
  const registration = data?.registration;

  const canPrepare = usePermission('AssetRegistrations.Prepare').hasPermission;
  const [editHeaderOpen, setEditHeaderOpen] = useState(false);

  // Inline entry-row state (DEP-042).
  const [line, setLine] = useState({ ...emptyLine });
  const [selectedReceiptId, setSelectedReceiptId] = useState('');
  const [selectedReceiptLineId, setSelectedReceiptLineId] = useState('');
  const [selectedCountId, setSelectedCountId] = useState('');
  const [selectedCountLineId, setSelectedCountLineId] = useState('');
  const [selectedCountLine, setSelectedCountLine] = useState<CountLineResponse | null>(null);
  const [assetQuery, setAssetQuery] = useState('');
  const [receiptQuery, setReceiptQuery] = useState('');
  const [countQuery, setCountQuery] = useState('');
  const [touched, setTouched] = useState(false);
  const [successMessage, setSuccessMessage] = useState('');
  const [detailLine, setDetailLine] = useState<AssetRegistrationLineResponse | null>(null);

  // DEP-040: registration is always recorded in the active base currency (code only).
  const { data: currencies } = useCurrenciesList(true);
  const baseCurrencyCode = (currencies ?? []).find((currency) => currency.isBase)?.code ?? '';

  const { data: assets, isLoading: assetsLoading } = useAssetsList({
    status: 'Draft',
    search: assetQuery || undefined,
    page: 1,
    pageSize: LOOKUP_PAGE_SIZE,
  });
  const { data: groups } = useAssetGroupsList();
  const { data: completedReceipts } = useReceiptsList({
    status: 'Completed',
    search: receiptQuery || undefined,
    page: 1,
    pageSize: LOOKUP_PAGE_SIZE,
  });
  const { data: completedCounts } = useCountsList({
    status: 'Completed',
    search: countQuery || undefined,
    page: 1,
    pageSize: LOOKUP_PAGE_SIZE,
  });

  const addLine = useAddRegistrationLine(assetOperationId);
  const lineErrors = fieldErrorsFrom(addLine.error);
  const set = (field: keyof typeof line, value: string) =>
    setLine((prev) => ({ ...prev, [field]: value }));

  const sourceType = registration?.sourceType ?? 'Direct';
  const isDirect = sourceType === 'Direct';
  const isOpening = sourceType === 'OpeningBalance';
  const isReceiptSource = sourceType === 'Receipt';
  const isCountSource = sourceType === 'Count';

  const acquisitionType = line.acquisitionType;
  const isPurchase = acquisitionType === 'Purchase';

  // Display toggles must follow the lines actually stored, not only the entry
  // row's selected acquisition type: a registration viewed with a non-purchase
  // entry selected still needs to show the unit price of its purchase lines.
  const hasUnitPriceLines = (data?.lines ?? []).some((stored) => stored.unitPrice != null);
  const hasMeasurementLines = (data?.lines ?? []).some(
    (stored) => stored.measurementAmount != null,
  );
  const showUnitPriceColumn = isPurchase || hasUnitPriceLines;
  const showMeasurementColumn = !isPurchase || hasMeasurementLines;

  // DEP-042: a direct/opening line names its card; a receipt/count line takes its
  // asset from the source line. The preset (`?assetId=`) preselects the card.
  const effectiveAssetId =
    (isDirect || isOpening) && presetAssetId && !line.assetId ? presetAssetId : line.assetId;
  const presetNotice =
    (isDirect || isOpening) && presetAssetId
      ? 'تم تحديد الأصل من بطاقة الموجود — اختره من القائمة لإضافته كسطر.'
      : undefined;

  const countCreatesCard =
    isCountSource && selectedCountLine != null && !selectedCountLine.assetId;
  // DEP-043: the quantity is declared only when the card's own quantity is not the
  // source of truth (direct/opening, or a count line that creates a card).
  const quantityIsEditable = isDirect || isOpening || countCreatesCard;
  const selectedAssetQuantity =
    assets?.items.find((asset) => String(asset.id) === effectiveAssetId)?.quantity ?? 1;
  const effectiveQuantity = line.quantity ? Number(line.quantity) : selectedAssetQuantity;
  const purchaseFromHeader = isPurchase && !isReceiptSource;

  const acquisitionDateLabel =
    acquisitionType === 'OpeningBalance' ? 'تاريخ التقييم الافتتاحي' : 'تاريخ التقييم';

  useEffect(() => {
    if (!successMessage) return;
    const timer = setTimeout(() => setSuccessMessage(''), 3000);
    return () => clearTimeout(timer);
  }, [successMessage]);

  // DEP-042: purchase facts shown read-only come from the selected receipt line /
  // registration header.
  const selectedReceipt = (completedReceipts?.items ?? []).find(
    (receipt) => String(receipt.assetOperationId) === selectedReceiptId,
  );
  const derivedPurchaseDate = selectedReceipt?.operationDate ?? registration?.operationDate;

  // Validation shared by the submit guard and the inline error messages.
  const amountError = purchaseFromHeader
    ? !(Number(line.unitPrice) > 0)
      ? 'سعر الوحدة مطلوب ويجب أن يكون أكبر من صفر'
      : undefined
    : isPurchase
      ? undefined
      : !(Number(line.measurementAmount) > 0)
        ? 'مبلغ التقييم مطلوب ويجب أن يكون أكبر من صفر'
        : undefined;
  const quantityError =
    quantityIsEditable && (!Number.isInteger(effectiveQuantity) || effectiveQuantity < 1)
      ? 'الكمية مطلوبة ويجب أن تكون 1 أو أكثر'
      : undefined;
  const assetError =
    (isDirect || isOpening) && !effectiveAssetId ? 'الأصل مطلوب' : undefined;
  const receiptLineError =
    isReceiptSource && !selectedReceiptLineId ? 'سطر الاستلام مطلوب' : undefined;
  const countLineError =
    isCountSource && !selectedCountLineId ? 'سطر الجرد مطلوب' : undefined;
  const countGroupError =
    countCreatesCard && !line.assetGroupId
      ? 'مجموعة الأصول مطلوبة لإنشاء بطاقة الموجود غير المسجَّل'
      : undefined;
  const visible = (message: string | undefined) => (touched ? message : undefined);

  const onAddLine = async () => {
    setTouched(true);
    if (
      amountError ||
      quantityError ||
      assetError ||
      receiptLineError ||
      countLineError ||
      countGroupError
    ) {
      return;
    }

    // DEP-040: currency/rate not sent; backend enforces base currency.
    // DEP-042: purchase receipt facts are derived on the server (values sent but ignored).
    // DEP-043: the direct-purchase line declares the unit price; the server derives
    // PurchaseCost = UnitPrice × the card's frozen quantity. Quantity 0 means "use
    // the card's frozen quantity" (receipt sources and existing count lines).
    const payload: AddRegistrationLineRequest = {
      assetId: isDirect || isOpening
        ? effectiveAssetId
          ? Number(effectiveAssetId)
          : undefined
        : isCountSource
          ? selectedCountLine?.assetId ?? undefined
          : undefined,
      assetGroupId:
        countCreatesCard && line.assetGroupId ? Number(line.assetGroupId) : undefined,
      sourceAssetReceiptLineId: isReceiptSource ? Number(selectedReceiptLineId) : undefined,
      sourceCountLineId: isCountSource ? Number(selectedCountLineId) : undefined,
      acquisitionType: line.acquisitionType,
      unitPrice: purchaseFromHeader && line.unitPrice ? Number(line.unitPrice) : undefined,
      quantity: quantityIsEditable ? effectiveQuantity : 0,
      additionalCosts: 0,
      measurementAmount:
        !isPurchase && line.measurementAmount ? Number(line.measurementAmount) : undefined,
      residualValueBaseAmount: line.residualValueBaseAmount
        ? Number(line.residualValueBaseAmount)
        : undefined,
      sourcePartyId: !isPurchase && line.sourcePartyId ? Number(line.sourcePartyId) : undefined,
      documentNumber:
        !isPurchase && line.documentNumber.trim() ? line.documentNumber.trim() : undefined,
      acquisitionDate: !isPurchase ? toIsoDate(line.acquisitionDate) : undefined,
      availableForUseDate: toIsoDate(line.availableForUseDate),
      accumulatedDepreciation: isOpening
        ? Number(line.accumulatedDepreciation || '0')
        : 0,
      accumulatedImpairment: isOpening ? Number(line.accumulatedImpairment || '0') : 0,
      notes: line.notes.trim() || undefined,
    };

    try {
      await addLine.mutateAsync(payload);
    } catch {
      // The mutation error is rendered from `addLine.error`; stop here so the
      // rejection is not reported as an unhandled promise.
      return;
    }

    setLine((prev) => ({ ...emptyLine, acquisitionType: prev.acquisitionType }));
    setSelectedReceiptLineId('');
    setSelectedCountLineId('');
    setSelectedCountLine(null);
    setTouched(false);
    setSuccessMessage('تمت إضافة السطر بنجاح.');
    refetch();
  };

  const submitOnEnter = (event: ReactKeyboardEvent<HTMLInputElement>) => {
    if (event.key === 'Enter') {
      event.preventDefault();
      void onAddLine();
    }
  };

  // DEP-042: columns adapt to the selected acquisition type.
  const lineColumns: DataGridColumn<AssetRegistrationLineResponse>[] = [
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
      id: 'acquisitionType',
      accessorKey: 'acquisitionType',
      header: 'نوع الاقتناء',
      cell: (row) => labelFor(acquisitionTypeLabels, row.acquisitionType),
    },
    {
      id: 'quantity',
      header: 'الكمية',
      align: 'center' as const,
      width: 90,
      cell: (row: AssetRegistrationLineResponse) => (
        <span className="tabular-nums">{row.quantity}</span>
      ),
    },
    ...(showUnitPriceColumn
      ? [
          {
            id: 'unitPrice',
            header: 'سعر الوحدة',
            align: 'right' as const,
            width: 140,
            cell: (row: AssetRegistrationLineResponse) =>
              row.unitPrice != null ? (
                <MoneyDisplay value={row.unitPrice} currency={baseCurrencyCode} />
              ) : (
                '—'
              ),
          },
        ]
      : []),
    ...(isPurchase
      ? [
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
      : []),
    ...(showMeasurementColumn
      ? [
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
        ]
      : []),
    {
      id: 'acquisitionDate',
      header: isPurchase ? 'تاريخ الاقتناء' : acquisitionDateLabel,
      cell: (row) => (row.acquisitionDate ? formatDate(row.acquisitionDate) : '—'),
    },
    ...(isOpening
      ? [
          {
            id: 'accumulatedDepreciation',
            header: 'مجمع الإهلاك الافتتاحي',
            align: 'right' as const,
            cell: (row: AssetRegistrationLineResponse) =>
              row.accumulatedDepreciation != null
                ? formatNumber(row.accumulatedDepreciation)
                : '—',
          },
          {
            id: 'accumulatedImpairment',
            header: 'مجمع الهبوط الافتتاحي',
            align: 'right' as const,
            cell: (row: AssetRegistrationLineResponse) =>
              row.accumulatedImpairment != null
                ? formatNumber(row.accumulatedImpairment)
                : '—',
          },
        ]
      : []),
    {
      id: 'residualValueBaseAmount',
      header: 'القيمة المتبقية',
      align: 'right' as const,
      cell: (row) =>
        row.residualValueBaseAmount != null ? (
          <MoneyDisplay value={row.residualValueBaseAmount} currency={baseCurrencyCode} />
        ) : (
          '—'
        ),
    },
    { id: 'notes', header: 'ملاحظات', cell: (row) => row.notes ?? '—' },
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
            onChange={(value) => {
              const selected = assets?.items.find((asset) => String(asset.id) === value);
              set('assetId', value);
              set('quantity', selected ? String(selected.quantity) : '');
            }}
            onQueryChange={setAssetQuery}
            options={(assets?.items ?? []).map((asset) => ({
              value: String(asset.id),
              label: `${asset.code} — ${asset.name}`,
            }))}
            placeholder="اختر الأصل"
            searchPlaceholder="ابحث بالكود أو الاسم"
            emptyMessage="لا توجد أصول مسودة مطابقة"
            loading={assetsLoading}
            error={lineErrors.assetId ?? visible(assetError)}
            required
          />
        ) : isReceiptSource ? (
          <>
            <Combobox
              ariaLabel="إيصال الاستلام"
              size="compact"
              value={selectedReceiptId}
              onChange={(next) => {
                setSelectedReceiptId(next);
                setSelectedReceiptLineId('');
              }}
              onQueryChange={setReceiptQuery}
              options={(completedReceipts?.items ?? []).map((receipt) => ({
                value: String(receipt.assetOperationId),
                label: `${receipt.operationNumber} — ${formatDate(receipt.operationDate)}`,
              }))}
              placeholder="اختر الإيصال"
              searchPlaceholder="ابحث برقم الإيصال"
              emptyMessage="لا توجد إيصالات مكتملة مطابقة"
              error={lineErrors.sourceAssetReceiptLineId ?? visible(receiptLineError)}
              required
            />
            {selectedReceiptId ? (
              <ReceiptLineSelect
                receiptId={Number(selectedReceiptId)}
                value={selectedReceiptLineId}
                onSelect={(value) => setSelectedReceiptLineId(value)}
                error={lineErrors.sourceAssetReceiptLineId ?? visible(receiptLineError)}
              />
            ) : null}
          </>
        ) : isCountSource ? (
          <>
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
              options={(completedCounts?.items ?? []).map((count) => ({
                value: String(count.assetOperationId),
                label: `${count.operationNumber} — ${formatDate(count.operationDate)}`,
              }))}
              placeholder="اختر الجرد"
              searchPlaceholder="ابحث برقم الجرد"
              emptyMessage="لا توجد جرود مكتملة مطابقة"
              error={lineErrors.sourceCountLineId ?? visible(countLineError)}
              required
            />
            {selectedCountId ? (
              <CountLineSelect
                countId={Number(selectedCountId)}
                value={selectedCountLineId}
                onSelect={(value, selected) => {
                  setSelectedCountLineId(value);
                  setSelectedCountLine(selected);
                  set('quantity', selected && !selected.assetId ? '1' : '');
                }}
                error={lineErrors.sourceCountLineId ?? visible(countLineError)}
              />
            ) : null}
          </>
        ) : null}
        {countCreatesCard && selectedCountLine ? (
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
                error={lineErrors.assetGroupId ?? visible(countGroupError)}
                required
              />
            </CellField>
            <CellField label="الوصف (من الجرد)">
              <Input
                aria-label="الوصف (من الجرد)"
                size="compact"
                value={selectedCountLine.unregisteredDescription ?? ''}
                disabled
                readOnly
              />
            </CellField>
            <CellField label="الرقم المرصود (من الجرد)">
              <Input
                aria-label="الرقم المرصود (من الجرد)"
                size="compact"
                value={selectedCountLine.observedSerialNumber ?? ''}
                disabled
                readOnly
              />
            </CellField>
          </>
        ) : null}
      </div>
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
    unitPrice: purchaseFromHeader ? (
      <Input
        aria-label="سعر الوحدة"
        size="compact"
        type="number"
        step="0.01"
        value={line.unitPrice}
        onChange={(event) => set('unitPrice', event.target.value)}
        onKeyDown={submitOnEnter}
        error={lineErrors.unitPrice ?? visible(amountError)}
        required
      />
    ) : (
      <span className="text-body-sm text-[var(--color-on-surface-variant)]">
        تُشتق من الاستلام
      </span>
    ),
    quantity: quantityIsEditable ? (
      <Input
        aria-label="الكمية"
        size="compact"
        type="number"
        min={1}
        step={1}
        value={line.quantity || String(effectiveQuantity)}
        onChange={(event) => set('quantity', event.target.value)}
        onKeyDown={submitOnEnter}
        error={lineErrors.quantity ?? visible(quantityError)}
        required
      />
    ) : (
      <span className="text-body-sm text-[var(--color-on-surface-variant)]">
        تُشتق من المصدر
      </span>
    ),
    additionalCosts: (
      <span className="text-body-sm text-[var(--color-on-surface-variant)]">
        تُشتق من العملية
      </span>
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
        error={lineErrors.measurementAmount ?? visible(amountError)}
        required
      />
    ),
    acquisitionDate: isPurchase ? (
      <span className="text-body-sm text-[var(--color-on-surface-variant)]">
        {derivedPurchaseDate ? formatDate(derivedPurchaseDate) : '—'}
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
        aria-label="القيمة المتبقية"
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
        aria-label="ملاحظات"
        size="compact"
        value={line.notes}
        onChange={(event) => set('notes', event.target.value)}
        onKeyDown={submitOnEnter}
        error={lineErrors.notes}
      />
    ),
    details: (
      <Button
        type="button"
        variant="primary"
        size="xs"
        loading={addLine.isPending}
        onClick={() => void onAddLine()}
      >
        إضافة السطر
      </Button>
    ),
  };

  const addLineRow =
    canPrepare && registration?.status === 'Draft' ? (
      <>
        <tr className="border-t-2 border-t-[var(--color-primary)] bg-[color-mix(in_srgb,var(--color-primary-container)_8%,transparent)]">
          {lineColumns.map((column) => (
            <td key={column.id} className="px-3 py-2 align-top">
              {entryCells[column.id ?? ''] ?? '—'}
            </td>
          ))}
        </tr>
        {presetNotice || (touched && amountError) || addLine.error || successMessage ? (
          <tr>
            <td colSpan={lineColumns.length} className="px-3 py-2">
              <div className="flex flex-col gap-2">
                {presetNotice ? <Alert variant="info">{presetNotice}</Alert> : null}
                {touched && amountError ? (
                  <Alert variant="error" role="alert">
                    {amountError}
                  </Alert>
                ) : null}
                {addLine.error ? (
                  <Alert variant="error" role="alert">
                    {getQueryErrorMessage(addLine.error)}
                  </Alert>
                ) : null}
                {successMessage ? <Alert variant="success">{successMessage}</Alert> : null}
              </div>
            </td>
          </tr>
        ) : null}
      </>
    ) : undefined;

  if (isLoading && !data) {
    return (
      <Page title="تفاصيل تسجيل الأصل" loading>
        {null}
      </Page>
    );
  }
  if (error || !data || !registration) {
    return (
      <Page title="تفاصيل تسجيل الأصل">
        <p role="alert" className="text-body-md text-[var(--color-error)]">
          {error ? getQueryErrorMessage(error) : 'لم يتم العثور على عملية التسجيل.'}
        </p>
      </Page>
    );
  }

  const r = registration;
  const editable = r.status === 'Draft';
  const processingFollowUp =
    r.processingState === 'Pending' || r.processingState === 'NeedsIntervention';

  const registrationSummary = (
    <dl className="flex flex-col gap-4">
      <div className="grid grid-cols-1 gap-4 lg:grid-cols-4">
        <div className="flex flex-col gap-1 rounded-lg bg-[var(--color-surface-container-lowest)] p-4 lg:border-e lg:border-[var(--color-outline-variant)]">
          <dt className="text-label-sm text-[var(--color-on-surface-variant)]">
            التكلفة المعترف بها
          </dt>
          <dd>
            <MoneyDisplay
              value={r.totalRecognizedCost}
              currency={baseCurrencyCode}
              className="!text-headline-md tabular-nums"
            />
          </dd>
        </div>
        <div className="grid grid-cols-1 gap-3 sm:grid-cols-3 lg:col-span-2 lg:border-e lg:border-[var(--color-outline-variant)] lg:px-4">
          <div className="flex flex-col gap-1">
            <dt className="text-label-sm text-[var(--color-on-surface-variant)]">المصدر</dt>
            <dd className="text-body-md text-[var(--color-on-surface)]">
              {labelFor(registrationSourceLabels, r.sourceType)}
            </dd>
          </div>
          <div className="flex flex-col gap-1">
            <dt className="text-label-sm text-[var(--color-on-surface-variant)]">رقم المستند</dt>
            <dd className="text-body-md text-[var(--color-on-surface)]">
              {r.documentNumber ?? '—'}
            </dd>
          </div>
          <div className="flex flex-col gap-1">
            <dt className="text-label-sm text-[var(--color-on-surface-variant)]">
              الحساب المقابل
            </dt>
            <dd className="text-body-md text-[var(--color-on-surface)]">
              {r.counterAccountName ?? (r.counterAccountId ? `#${r.counterAccountId}` : '—')}
            </dd>
          </div>
        </div>
        <div className="grid grid-cols-2 gap-3 lg:col-span-1 lg:ps-4">
          <div className="flex flex-col gap-1">
            <dt className="text-label-sm text-[var(--color-on-surface-variant)]">
              تاريخ الاعتماد
            </dt>
            <dd className="text-body-md text-[var(--color-on-surface)]">
              {r.approvedAt ? formatDateTime(r.approvedAt) : '—'}
            </dd>
          </div>
          <div className="flex flex-col gap-1">
            <dt className="text-label-sm text-[var(--color-on-surface-variant)]">
              تاريخ التنفيذ
            </dt>
            <dd className="text-body-md text-[var(--color-on-surface)]">
              {r.executedAt ? formatDateTime(r.executedAt) : '—'}
            </dd>
          </div>
        </div>
      </div>
      <div className="border-t border-[var(--color-outline-variant)] pt-4">
        <dt className="text-label-sm text-[var(--color-on-surface-variant)]">ملاحظات</dt>
        <dd className="mt-1 whitespace-pre-wrap text-body-md text-[var(--color-on-surface)]">
          {r.notes ?? '—'}
        </dd>
      </div>
    </dl>
  );

  return (
    <OperationDetailShell
      type="Registration"
      assetOperationId={assetOperationId}
      operationNumber={r.operationNumber}
      status={r.status}
      operationDate={formatDate(r.operationDate)}
      rowVersion={r.rowVersion}
      processingState={r.processingState}
      onChanged={() => refetch()}
      disabledReason={editable ? undefined : 'لا يمكن تعديل المستند في حالته الحالية.'}
      extraActions={
        <div className="flex gap-2">
          {editable && canPrepare ? (
            <Button variant="outline" size="sm" onClick={() => setEditHeaderOpen(true)}>
              تعديل الرأس
            </Button>
          ) : null}
          {processingFollowUp ? (
            <Button
              variant="outline"
              size="sm"
              onClick={() => navigate(`/assets/operations/${assetOperationId}`)}
            >
              متابعة الترحيل
            </Button>
          ) : null}
        </div>
      }
      summary={registrationSummary}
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
            footerRow={addLineRow}
            pagination={{ pageIndex: linePage - 1, pageSize: LINE_PAGE_SIZE }}
            totalItems={data.totalLineCount}
            onPageChange={(pageIndex) => setLinePage(pageIndex + 1)}
            columns={lineColumns}
          />
        </CardContent>
      </Card>

      {detailLine ? (
        <LineDetailDialog
          line={detailLine}
          baseCurrencyCode={baseCurrencyCode}
          onClose={() => setDetailLine(null)}
        />
      ) : null}

      {editHeaderOpen ? (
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
      ) : null}
    </OperationDetailShell>
  );
}
