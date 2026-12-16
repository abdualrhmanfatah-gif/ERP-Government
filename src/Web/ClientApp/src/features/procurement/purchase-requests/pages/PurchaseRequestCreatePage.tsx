import { useNavigate } from 'react-router-dom';
import { Page, Button } from '@/components/ui';
import { useCreatePurchaseRequest } from '../hooks/usePurchaseRequests';
import { useItemsList, useUnitsList, useDepartmentsList, useCostCentersList } from '../shared/catalog-hooks';
import { PurchaseRequestForm } from '../components/PurchaseRequestForm';
import type { CreatePurchaseRequestFormData } from '../shared/schemas';

export default function PurchaseRequestCreatePage() {
  const navigate = useNavigate();
  const createMutation = useCreatePurchaseRequest();

  const { data: items, isLoading: itemsLoading } = useItemsList();
  const { data: units, isLoading: unitsLoading } = useUnitsList();
  const { data: departments, isLoading: departmentsLoading } = useDepartmentsList();
  const { data: costCenters, isLoading: costCentersLoading } = useCostCentersList();

  const isLoading = itemsLoading || unitsLoading || departmentsLoading || costCentersLoading;

  async function onSubmit(data: CreatePurchaseRequestFormData) {
    const id = await createMutation.mutateAsync(data);
    navigate(`/procurement/purchase-requests/${id}`);
  }

  return (
    <Page
      title="طلب شراء جديد"
      description="إضافة طلب شراء إلى دورة المشتريات"
      maxWidth="full"
      loading={isLoading}
      onBack={() => navigate('/procurement/purchase-requests')}
      actions={
        <div className="flex gap-2">
          <Button variant="ghost" type="button" onClick={() => navigate('/procurement/purchase-requests')}>
            إلغاء
          </Button>
          <Button variant="primary" type="submit" form="purchase-request-form" loading={createMutation.isPending}>
            إنشاء طلب الشراء
          </Button>
        </div>
      }
    >
      <PurchaseRequestForm
        constrainHeader
        formId="purchase-request-form"
        showActions={false}
        onSubmit={onSubmit}
        onCancel={() => navigate('/procurement/purchase-requests')}
        isPending={createMutation.isPending}
        isCreate
        itemOptions={items ?? []}
        unitOptions={units ?? []}
        departmentOptions={departments ?? []}
        costCenterOptions={costCenters ?? []}
      />
    </Page>
  );
}
