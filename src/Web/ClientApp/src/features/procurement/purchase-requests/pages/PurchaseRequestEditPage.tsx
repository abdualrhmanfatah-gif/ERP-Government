import { useEffect } from 'react';
import { useNavigate, useParams } from 'react-router-dom';
import { Page, Button, EmptyState } from '@/components/ui';
import { usePurchaseRequestDetail, useUpdatePurchaseRequest } from '../hooks/usePurchaseRequests';
import { useItemsList, useUnitsList, useDepartmentsList, useCostCentersList } from '../shared/catalog-hooks';
import { PurchaseRequestForm } from '../components/PurchaseRequestForm';
import type { CreatePurchaseRequestFormData } from '../shared/schemas';
import { getQueryErrorMessage } from '@/shared/api/query-error';

export default function PurchaseRequestEditPage() {
  const { id } = useParams<{ id: string }>();
  const numericId = Number(id);
  const navigate = useNavigate();
  const { data: detail, isLoading: detailLoading, error, refetch } = usePurchaseRequestDetail(numericId);
  const updateMutation = useUpdatePurchaseRequest();

  const { data: items, isLoading: itemsLoading } = useItemsList();
  const { data: units, isLoading: unitsLoading } = useUnitsList();
  const { data: departments, isLoading: departmentsLoading } = useDepartmentsList();
  const { data: costCenters, isLoading: costCentersLoading } = useCostCentersList();

  const isLoading = detailLoading || itemsLoading || unitsLoading || departmentsLoading || costCentersLoading;

  useEffect(() => {
    if (detail && detail.status !== 'Draft') {
      navigate(`/procurement/purchase-requests/${numericId}`, { replace: true });
    }
  }, [detail, navigate, numericId]);

  async function onSubmit(data: CreatePurchaseRequestFormData) {
    await updateMutation.mutateAsync({ id: numericId, data });
    navigate(`/procurement/purchase-requests/${numericId}`);
  }

  if (isLoading) {
    return <Page title="" loading>{null}</Page>;
  }

  if (error) {
    return (
      <Page title="" error={getQueryErrorMessage(error)} onRetry={() => refetch()}>
        {null}
      </Page>
    );
  }

  if (!detail) {
    return (
      <Page title="" onBack={() => navigate('/procurement/purchase-requests')}>
        <EmptyState message="طلب الشراء غير موجود" />
      </Page>
    );
  }

  if (detail.status !== 'Draft') {
    return <Page title="" loading>{null}</Page>;
  }

  return (
    <Page
      title={`تعديل طلب شراء ${detail.requestNumber}`}
      description="تحديث بيانات طلب الشراء وبنوده"
      maxWidth="full"
      onBack={() => navigate(`/procurement/purchase-requests/${numericId}`)}
      actions={
        <div className="flex gap-2">
          <Button variant="ghost" type="button" onClick={() => navigate(`/procurement/purchase-requests/${numericId}`)}>
            إلغاء
          </Button>
          <Button variant="primary" type="submit" form="purchase-request-form" loading={updateMutation.isPending}>
            حفظ
          </Button>
        </div>
      }
    >
      <PurchaseRequestForm
        constrainHeader
        formId="purchase-request-form"
        showActions={false}
        initialData={detail}
        onSubmit={onSubmit}
        onCancel={() => navigate(`/procurement/purchase-requests/${numericId}`)}
        isPending={updateMutation.isPending}
        itemOptions={items ?? []}
        unitOptions={units ?? []}
        departmentOptions={departments ?? []}
        costCenterOptions={costCenters ?? []}
      />
    </Page>
  );
}
