import { useMemo, useState } from 'react';
import { useParams, useNavigate } from 'react-router-dom';
import { useBudgetDetail, useUpdateBudget, useSubmitBudget, useApproveBudget, useActivateBudget, useSuspendBudget, useCloseBudget, useCancelBudget } from '../../hooks/useBudgets';
import { useBudgetItemsTree, useCreateBudgetItem, useUpdateBudgetItem } from '../../hooks/useBudgetItems';
import { useBudgetItemAllocationsList, useCreateBudgetItemAllocation, useUpdateBudgetItemAllocation } from '../../hooks/useBudgetItemAllocations';
import { useBudgetItemFormFields } from '../../hooks/useBudgetItemFormFields';
import { budgetStatusLabels, BudgetStatus } from '../../shared/types';
import { BUDGET_PERMISSIONS } from '@/shared/constants/permissions';
import { BudgetItemTree } from '@/components/BudgetingBudgetItemTree';
import { ApprovalHistoryPanel } from '@/components/BudgetingApprovalHistoryPanel';
import { MonthlyPlanEditor } from '@/components/BudgetingMonthlyPlanEditor';
import { BudgetForm } from '../components/BudgetForm';
import { useBudgetTypesList } from '../../budget-types/hooks/useBudgetTypes';
import { useFiscalYearsList } from '../../../financial-settings/hooks/useFiscalYears';
import { useFundsList } from '../../funds/hooks/useFunds';

import { Page, Button, Badge, Card, Stack, Label, ConfirmDialog, Switch, Input, Select, Textarea } from '@/components/ui';
import { ArrowRight, Plus, Calendar, Pencil, X, Check } from 'lucide-react';
import { notify } from '@/features/notifications/notify';
import { handleLifecycleError } from '@/shared/api/result-to-ui';
import type { BudgetItemDto } from '@/web-api-client';

interface LifecycleAction {
  key: string;
  label: string;
  permission?: string;
  confirmMessage?: string;
}

function findBudgetItem(nodes: BudgetItemDto[], id: number): BudgetItemDto | undefined {
  for (const n of nodes) {
    if (n.id === id) return n;
    if (n.children) {
      const found = findBudgetItem(n.children, id);
      if (found) return found;
    }
  }
  return undefined;
}

const budgetActions: Record<string, LifecycleAction[]> = {
  [BudgetStatus.Draft]: [
    { key: 'submit', label: 'إرسال للمراجعة', permission: BUDGET_PERMISSIONS.Budgets.Submit, confirmMessage: 'هل أنت متأكد من إرسال هذه الموازنة للمراجعة؟' },
  ],
  [BudgetStatus.Submitted]: [
    { key: 'approve', label: 'اعتماد', permission: BUDGET_PERMISSIONS.Budgets.Approve, confirmMessage: 'هل أنت متأكد من اعتماد هذه الموازنة؟' },
  ],
  [BudgetStatus.Approved]: [
    { key: 'activate', label: 'تفعيل', permission: BUDGET_PERMISSIONS.Budgets.Activate, confirmMessage: 'هل أنت متأكد من تفعيل هذه الموازنة؟' },
  ],
  [BudgetStatus.Active]: [
    { key: 'suspend', label: 'تعليق', permission: BUDGET_PERMISSIONS.Budgets.Suspend, confirmMessage: 'هل أنت متأكد من تعليق هذه الموازنة؟' },
    { key: 'close', label: 'إغلاق', permission: BUDGET_PERMISSIONS.Budgets.Close, confirmMessage: 'هل أنت متأكد من إغلاق هذه الموازنة؟' },
  ],
  [BudgetStatus.Suspended]: [
    { key: 'activate', label: 'إعادة تفعيل', permission: BUDGET_PERMISSIONS.Budgets.Activate },
    { key: 'cancel', label: 'إلغاء', permission: BUDGET_PERMISSIONS.Budgets.Cancel, confirmMessage: 'هل أنت متأكد من إلغاء هذه الموازنة؟' },
  ],
};

export default function BudgetDetailPage() {
  const { id } = useParams<{ id: string }>();
  const navigate = useNavigate();
  const budgetId = Number(id);
  const can = (_p?: string) => true;

  const transitionHooks: Record<string, ReturnType<typeof useSubmitBudget>> = {
    submit: useSubmitBudget(),
    approve: useApproveBudget(),
    activate: useActivateBudget(),
    suspend: useSuspendBudget(),
    close: useCloseBudget(),
    cancel: useCancelBudget(),
  };

  const { data: budget, isLoading } = useBudgetDetail(budgetId);
  const { data: tree } = useBudgetItemsTree(budgetId);
  const { data: allocations = [] } = useBudgetItemAllocationsList(budgetId);
  const createItem = useCreateBudgetItem();
  const createAllocation = useCreateBudgetItemAllocation();
  const updateAllocation = useUpdateBudgetItemAllocation();
  const updateBudget = useUpdateBudget();
  const { costCenterOptions, accountOptions, classificationOptions } = useBudgetItemFormFields();
  const { data: budgetTypes = [] } = useBudgetTypesList();
  const { data: fiscalYears = [] } = useFiscalYearsList(true);
  const { data: funds = [] } = useFundsList();

  const [pendingAction, setPendingAction] = useState<string | null>(null);
  const [confirmingAction, setConfirmingAction] = useState<LifecycleAction | null>(null);
  const [isEditingBudget, setIsEditingBudget] = useState(false);
  const [showAddItem, setShowAddItem] = useState(false);
  const [newItemCode, setNewItemCode] = useState('');
  const [newItemName, setNewItemName] = useState('');
  const [newAccountId, setNewAccountId] = useState<number>(0);
  const [newCostCenterId, setNewCostCenterId] = useState<number>(0);
  const [newClassificationId, setNewClassificationId] = useState<number>(0);
  const [newRemarks, setNewRemarks] = useState('');
  const [newAllowOverrun, setNewAllowOverrun] = useState(false);
  const [newProposedAmount, setNewProposedAmount] = useState<number>(0);
  const [selectedItemId, setSelectedItemId] = useState<number | null>(null);
  const [isEditingItem, setIsEditingItem] = useState(false);
  const [editItemName, setEditItemName] = useState('');
  const [editAccountId, setEditAccountId] = useState<number>(0);
  const [editCostCenterId, setEditCostCenterId] = useState<number>(0);
  const [editClassificationId, setEditClassificationId] = useState<number>(0);
  const [editAllowOverrun, setEditAllowOverrun] = useState(false);
  const [editRemarks, setEditRemarks] = useState('');
  const [editProposedAmount, setEditProposedAmount] = useState<number>(0);

  const updateItem = useUpdateBudgetItem();

  const itemDetail = useMemo(() => {
    if (!selectedItemId || !tree) return undefined;
    return findBudgetItem(tree, selectedItemId);
  }, [selectedItemId, tree]);

  const selectedItemAllocation = useMemo(() => {
    if (!selectedItemId) return undefined;
    return allocations.find((a) => a.budgetItemId === selectedItemId);
  }, [selectedItemId, allocations]);

  const isEditable = budget?.status === BudgetStatus.Draft
    || budget?.status === BudgetStatus.Active
    || budget?.status === BudgetStatus.Suspended;
  const canAddItems = isEditable;
  const isTerminal = budget?.status === BudgetStatus.Closed || budget?.status === BudgetStatus.Cancelled;

  async function handleLifecycleAction(actionKey: string) {
    const hook = transitionHooks[actionKey];
    if (!hook || !budget) return;
    setPendingAction(actionKey);
    try {
      await hook.mutateAsync({ id: budgetId, rowVersion: budget.rowVersion });
    } catch (err: unknown) {
      let detail = '';
      if (err instanceof Error && 'response' in err) {
        const body = (err as { response: string }).response;
        try { detail = JSON.parse(body).join(', '); } catch { detail = body || err.message; }
      } else if (err instanceof Error) {
        detail = err.message;
      }
      notify({ type: 'error', title: detail || 'حدث خطأ' });
    } finally {
      setPendingAction(null);
    }
  }

  async function handleAddItem() {
    if (!newItemCode.trim() || !newItemName.trim()) return;
    try {
      const newItemId = await createItem.mutateAsync({
        budgetId,
        itemCode: newItemCode,
        itemName: newItemName,
        accountId: newAccountId || undefined,
        costCenterId: newCostCenterId || undefined,
        budgetClassificationId: newClassificationId || undefined,
        remarks: newRemarks || undefined,
        allowOverrun: newAllowOverrun || undefined,
      });
      if (newProposedAmount > 0 && newItemId) {
        await createAllocation.mutateAsync({
          budgetId,
          budgetItemId: Number(newItemId),
          proposedAmount: newProposedAmount,
        });
      }
      setNewItemCode('');
      setNewItemName('');
      setNewAccountId(0);
      setNewCostCenterId(0);
      setNewClassificationId(0);
      setNewRemarks('');
      setNewAllowOverrun(false);
      setNewProposedAmount(0);
      setShowAddItem(false);
    } catch (err) {
      handleLifecycleError(err);
    }
  }

  function startEditItem() {
    if (!itemDetail) return;
    setEditItemName(itemDetail.itemName ?? '');
    setEditAccountId(itemDetail.accountId ?? 0);
    setEditCostCenterId(itemDetail.costCenterId ?? 0);
    setEditClassificationId(itemDetail.budgetClassificationId ?? 0);
    setEditAllowOverrun(itemDetail.allowOverrunEffective ?? false);
    setEditRemarks(itemDetail.remarks ?? '');
    setEditProposedAmount(selectedItemAllocation?.proposedAmount ?? 0);
    setIsEditingItem(true);
  }

  function cancelEditItem() {
    setIsEditingItem(false);
  }

  async function handleSaveItem() {
    if (!itemDetail || !editItemName.trim() || !itemDetail.rowVersion) return;
    try {
      await updateItem.mutateAsync({
        budgetId,
        itemId: itemDetail.id!,
        itemName: editItemName,
        accountId: editAccountId || undefined,
        costCenterId: editCostCenterId || undefined,
        budgetClassificationId: editClassificationId || undefined,
        allowOverrun: editAllowOverrun,
        remarks: editRemarks || undefined,
        rowVersion: itemDetail.rowVersion ?? '',
      });
      if (selectedItemAllocation && editProposedAmount !== selectedItemAllocation.proposedAmount && selectedItemAllocation.rowVersion) {
        await updateAllocation.mutateAsync({
          id: selectedItemAllocation.id!,
          budgetId,
          proposedAmount: editProposedAmount,
          rowVersion: selectedItemAllocation.rowVersion ?? '',
        });
      } else if (!selectedItemAllocation && editProposedAmount > 0) {
        await createAllocation.mutateAsync({
          budgetId,
          budgetItemId: itemDetail.id!,
          proposedAmount: editProposedAmount,
        });
      }
      setIsEditingItem(false);
    } catch (err) {
      handleLifecycleError(err);
    }
  }

  return (
    <Page
      title={budget?.budgetName ?? ''}
      description={
        budget
          ? [
              budget.budgetNumber,
              budget.fundName && `الصندوق: ${budget.fundName}`,
              budget.effectiveFrom && `من تاريخ: ${budget.effectiveFrom.toLocaleDateString('ar-YE')}`,
            ]
              .filter(Boolean)
              .join('  ·  ')
          : undefined
      }
      loading={isLoading}
      error={!isLoading && !budget ? 'لم يتم العثور على الموازنة' : undefined}
      breadcrumbs={[{ label: 'الموازنات', path: '/budgeting/budgets' }, { label: budget?.budgetName ?? '' }]}
      actions={
        <Stack direction="row" gap="sm" align="center">
          {budget && (
            <Badge variant={
              budget.status === BudgetStatus.Active ? 'primary' :
              budget.status === BudgetStatus.Draft ? 'default' :
              budget.status === BudgetStatus.Submitted ? 'warning' :
              budget.status === BudgetStatus.Approved ? 'success' :
              budget.status === BudgetStatus.Suspended ? 'warning' :
              budget.status === BudgetStatus.Closed ? 'secondary' :
              budget.status === BudgetStatus.Cancelled ? 'destructive' :
              'default'
            }>
              {budget.status ? budgetStatusLabels[budget.status] : ''}
            </Badge>
          )}
          {!isTerminal && budget && (
            <>
              {(budgetActions[budget.status] ?? [])
                .filter((a) => can(a.permission))
                .map((action) => (
                  <Button
                    key={action.key}
                    variant="primary"
                    size="sm"
                    disabled={pendingAction === action.key}
                    onClick={() => {
                      if (action.confirmMessage) {
                        setConfirmingAction(action);
                        return;
                      }
                      handleLifecycleAction(action.key);
                    }}
                  >
                    {action.label}
                  </Button>
                ))}
              <ConfirmDialog
                open={confirmingAction !== null}
                onClose={() => setConfirmingAction(null)}
                onConfirm={() => {
                  if (confirmingAction) handleLifecycleAction(confirmingAction.key);
                  setConfirmingAction(null);
                }}
                title="تأكيد الإجراء"
                message={confirmingAction?.confirmMessage ?? ''}
              />
            </>
          )}
          {isEditable && budget && (
            <Button variant="ghost" size="icon" onClick={() => setIsEditingBudget(true)} aria-label="تعديل الموازنة">
              <Pencil size={18} />
            </Button>
          )}
          <Button variant="ghost" size="icon" onClick={() => navigate('/budgeting/budgets')} aria-label="العودة">
            <ArrowRight size={18} />
          </Button>
        </Stack>
      }
    >
      {isEditingBudget && budget && (
        <div className="mb-6">
          <BudgetForm
            readOnly={false}
            initialData={{
              budgetName: budget.budgetName ?? '',
              budgetTypeId: budget.budgetTypeId ?? 0,
              fiscalYearId: budget.fiscalYearId ?? 0,
              fundId: budget.fundId ?? 0,
              description: budget.description ?? '',
            }}
            budgetTypeOptions={budgetTypes.map((bt) => ({ value: String(bt.id), label: bt.name }))}
            fiscalYearOptions={fiscalYears.map((fy) => ({ value: String(fy.id), label: String(fy.yearNumber) }))}
            fundOptions={funds.map((f) => ({ value: String(f.id), label: f.fundName }))}
            onSubmit={async (data) => {
              await updateBudget.mutateAsync({ id: budgetId, budgetNumber: budget.budgetNumber, ...data, rowVersion: budget.rowVersion });
              setIsEditingBudget(false);
              notify({ type: 'success', title: 'تم تعديل الموازنة' });
            }}
            onCancel={() => setIsEditingBudget(false)}
            isPending={updateBudget.isPending}
          />
        </div>
      )}
      <Card variant="flat" padding="sm">
        <Stack direction="row" justify="between" align="center" className="mb-4">
          <Label>بنود الموازنة</Label>
          {canAddItems && (
            <Button variant="ghost" size="sm" onClick={() => setShowAddItem(true)}>
              <Plus size={14} className="ms-1" />
              إضافة بند
            </Button>
          )}
        </Stack>

        {showAddItem && (
          <Card variant="flat" className="mb-4">
            <Stack gap="md">
              <div className="grid grid-cols-1 md:grid-cols-3 gap-4">
                <Input
                  label="كود البند *"
                  type="text"
                  value={newItemCode}
                  onChange={(e) => setNewItemCode(e.target.value)}
                />
                <Input
                  label="اسم البند *"
                  type="text"
                  value={newItemName}
                  onChange={(e) => setNewItemName(e.target.value)}
                />
                <Input
                  label="المبلغ المقترح"
                  type="number"
                  value={newProposedAmount || ''}
                  onChange={(e) => setNewProposedAmount(Number(e.target.value))}
                  min="0"
                  step="0.01"
                />
              </div>

              <div className="grid grid-cols-1 md:grid-cols-3 gap-4">
                <Select
                  value={String(newAccountId)}
                  onChange={(e) => setNewAccountId(Number(e.target.value))}
                  label="الحساب"
                  options={[
                    { value: '0', label: 'اختر الحساب...' },
                    ...accountOptions.map((a) => ({ value: String(a.id), label: a.label })),
                  ]}
                />
                <Select
                  value={String(newCostCenterId)}
                  onChange={(e) => setNewCostCenterId(Number(e.target.value))}
                  label="مركز التكلفة"
                  options={[
                    { value: '0', label: 'اختر مركز التكلفة...' },
                    ...costCenterOptions.map((cc) => ({ value: String(cc.id), label: cc.label })),
                  ]}
                />
                <Select
                  value={String(newClassificationId)}
                  onChange={(e) => setNewClassificationId(Number(e.target.value))}
                  label="التصنيف"
                  options={[
                    { value: '0', label: 'اختر التصنيف...' },
                    ...classificationOptions.map((c) => ({ value: String(c.id), label: c.label })),
                  ]}
                />
              </div>

              <div className="grid grid-cols-1 md:grid-cols-3 gap-4">
                <Textarea
                  label="الملاحظات"
                  value={newRemarks}
                  onChange={(e) => setNewRemarks(e.target.value)}
                  rows={2}
                />
                <div className="flex items-center h-11 mt-5">
                  <Switch
                    checked={newAllowOverrun}
                    onChange={setNewAllowOverrun}
                    label="السماح بالتجاوز"
                  />
                </div>
                <div className="flex items-end justify-end gap-2 mt-5">
                  <Button variant="ghost" size="sm" onClick={() => setShowAddItem(false)}>
                    <X size={14} className="ms-1" />
                    إلغاء
                  </Button>
                  <Button variant="primary" size="sm" onClick={handleAddItem}>
                    <Check size={14} className="ms-1" />
                    إضافة البند
                  </Button>
                </div>
              </div>
            </Stack>
          </Card>
        )}

        <BudgetItemTree
          nodes={tree ?? []}
          selectedId={selectedItemId ?? undefined}
          canEdit={canAddItems}
          onAddChild={() => setShowAddItem(true)}
          onSelect={setSelectedItemId}
          onSelectItem={setSelectedItemId}
          selectedItemDetail={
            selectedItemId && itemDetail ? (
              <>
                <Card variant="outlined">
                  <Stack direction="row" justify="between" align="center" className="mb-4 pb-3 border-b border-[var(--color-outline-variant)]">
                    <Stack direction="row" gap="sm" align="center">
                      <span className="inline-flex items-center justify-center size-8 rounded-md bg-[var(--color-primary-container)] text-[var(--color-on-primary-container)] font-bold text-sm">
                        {itemDetail.itemCode}
                      </span>
                      <div>
                        <h3 className="font-semibold text-sm text-[var(--color-on-surface)]">
                          {itemDetail.itemName}
                        </h3>
                        {itemDetail.accountName && (
                          <span className="text-xs text-[var(--color-on-surface-variant)]">{itemDetail.accountName}</span>
                        )}
                      </div>
                    </Stack>
                    <Stack direction="row" gap="sm" align="center">
                      <Badge variant={itemDetail.isActive !== false ? 'success' : 'secondary'}>
                        {itemDetail.isActive !== false ? 'نشط' : 'معطل'}
                      </Badge>
                      {!isEditingItem && canAddItems && (
                        <Button variant="ghost" size="icon-xs" onClick={startEditItem} aria-label="تعديل البند">
                          <Pencil className="size-3.5" />
                        </Button>
                      )}
                    </Stack>
                  </Stack>

                  <Stack gap="md">
                    <div className="grid grid-cols-1 md:grid-cols-3 gap-4">
                      <Input
                        label="كود البند"
                        value={itemDetail.itemCode ?? ''}
                        readOnly
                        disabled
                      />
                      <Input
                        label="اسم البند"
                        value={isEditingItem ? editItemName : (itemDetail.itemName ?? '')}
                        readOnly={!isEditingItem}
                        disabled={!isEditingItem}
                        onChange={(e) => setEditItemName(e.target.value)}
                      />
                      <Input
                        label="المبلغ المقترح"
                        type="number"
                        value={isEditingItem ? (editProposedAmount || '') : (selectedItemAllocation?.proposedAmount ?? '')}
                        readOnly={!isEditingItem}
                        disabled={!isEditingItem}
                        onChange={isEditingItem ? (e) => setEditProposedAmount(Number(e.target.value)) : undefined}
                        min="0"
                        step="0.01"
                      />
                    </div>

                    <div className="grid grid-cols-1 md:grid-cols-3 gap-4">
                      <Select
                        label="الحساب"
                        value={isEditingItem ? String(editAccountId) : String(itemDetail.accountId ?? 0)}
                        disabled={!isEditingItem}
                        onChange={isEditingItem ? (e) => setEditAccountId(Number(e.target.value)) : undefined}
                        options={
                          isEditingItem
                            ? [{ value: '0', label: 'اختر الحساب...' }, ...accountOptions.map((a) => ({ value: String(a.id), label: a.label }))]
                            : [{ value: String(itemDetail.accountId ?? 0), label: itemDetail.accountName || 'غير محدد' }]
                        }
                      />
                      <Select
                        label="مركز التكلفة"
                        value={isEditingItem ? String(editCostCenterId) : String(itemDetail.costCenterId ?? 0)}
                        disabled={!isEditingItem}
                        onChange={isEditingItem ? (e) => setEditCostCenterId(Number(e.target.value)) : undefined}
                        options={
                          isEditingItem
                            ? [{ value: '0', label: 'اختر مركز التكلفة...' }, ...costCenterOptions.map((cc) => ({ value: String(cc.id), label: cc.label }))]
                            : [{ value: String(itemDetail.costCenterId ?? 0), label: itemDetail.costCenterName || 'غير محدد' }]
                        }
                      />
                      <Select
                        label="التصنيف"
                        value={isEditingItem ? String(editClassificationId) : String(itemDetail.budgetClassificationId ?? 0)}
                        disabled={!isEditingItem}
                        onChange={isEditingItem ? (e) => setEditClassificationId(Number(e.target.value)) : undefined}
                        options={
                          isEditingItem
                            ? [{ value: '0', label: 'اختر التصنيف...' }, ...classificationOptions.map((c) => ({ value: String(c.id), label: c.label }))]
                            : [{ value: String(itemDetail.budgetClassificationId ?? 0), label: itemDetail.budgetClassificationName || 'غير محدد' }]
                        }
                      />
                    </div>

                    <div className="grid grid-cols-1 md:grid-cols-3 gap-4">
                      <Textarea
                        label="الملاحظات"
                        value={isEditingItem ? editRemarks : (itemDetail.remarks ?? '')}
                        readOnly={!isEditingItem}
                        disabled={!isEditingItem}
                        onChange={(e) => setEditRemarks(e.target.value)}
                        rows={2}
                      />
                      <div className="flex items-center h-11 mt-5">
                        <Switch
                          checked={isEditingItem ? editAllowOverrun : (itemDetail.allowOverrunEffective ?? false)}
                          disabled={!isEditingItem}
                          onChange={isEditingItem ? setEditAllowOverrun : undefined}
                          label="السماح بالتجاوز"
                        />
                      </div>
                      <div>
                        {selectedItemAllocation?.approvedAmount != null && (
                          <Input
                            label="المبلغ المعتمد"
                            type="number"
                            value={selectedItemAllocation.approvedAmount}
                            readOnly
                            disabled
                          />
                        )}
                      </div>
                    </div>

                    {isEditingItem && (
                      <div className="flex items-center justify-end gap-2 pt-3 border-t border-[var(--color-outline-variant)]">
                        <Button variant="ghost" size="sm" onClick={cancelEditItem}>
                          <X size={14} className="ms-1" />
                          إلغاء
                        </Button>
                        <Button variant="primary" size="sm" onClick={handleSaveItem}>
                          <Check size={14} className="ms-1" />
                          حفظ التعديلات
                        </Button>
                      </div>
                    )}
                  </Stack>
                </Card>

                <Stack className="mt-4 pt-4 border-t border-[var(--color-outline-variant)]">
                  <Stack direction="row" gap="sm" align="center" className="mb-3">
                    <Calendar size={16} className="text-[var(--color-primary)]" />
                    <Label>الخطة الشهرية</Label>
                  </Stack>
                  <MonthlyPlanEditor
                    budgetItemId={selectedItemId}
                    appropriatedTotal={selectedItemAllocation?.approvedAmount ?? selectedItemAllocation?.proposedAmount ?? 0}
                  />
                </Stack>
              </>
            ) : undefined
          }
        />
      </Card>

      <ApprovalHistoryPanel
        decisions={[budget?.latestApproval].filter(Boolean)}
        title="سجل اعتمادات الموازنة"
      />
    </Page>
  );
}
