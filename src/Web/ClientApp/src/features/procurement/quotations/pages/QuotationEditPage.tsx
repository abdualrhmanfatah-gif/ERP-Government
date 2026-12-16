import { useEffect } from 'react';
import { useNavigate, useParams } from 'react-router-dom';
import { Page, Button, EmptyState } from '@/components/ui';
import { useQuotationDetail, useUpdateQuotation } from '../hooks/useQuotations';
import { usePartiesList } from '@/features/parties/hooks/useParties';
import { PartyType } from '@/features/parties/shared/types';
import { useUnitsList } from '@/features/inventory/units/hooks/useUnits';
import { useItemsList } from '@/features/inventory/items/hooks/useItems';
import { QuotationForm } from '../components/QuotationForm';
import type { CreateQuotationFormData } from '../shared/schemas';
import { getQueryErrorMessage } from '@/shared/api/query-error';

export default function QuotationEditPage() {
  const { id } = useParams<{ id: string }>();
  const numericId = Number(id);
  const navigate = useNavigate();
  const { data: detail, isLoading: detailLoading, error, refetch } = useQuotationDetail(numericId);
  const updateMutation = useUpdateQuotation();

  const { data: suppliersData, isLoading: suppliersLoading } = usePartiesList({ partyType: PartyType.Supplier });
  const { data: unitsData, isLoading: unitsLoading } = useUnitsList();
  const { data: itemsData, isLoading: itemsLoading } = useItemsList();

  const isLoading = detailLoading || suppliersLoading || unitsLoading || itemsLoading;

  useEffect(() => {
    if (detail && detail.status !== 'Draft') {
      navigate(`/procurement/quotations/${numericId}`, { replace: true });
    }
  }, [detail, navigate, numericId]);

  const supplierOptions = (suppliersData ?? []).map((party) => ({
    value: String(party.id),
    label: party.name,
  }));

  const currencyOptions = [
    { value: 'YER', label: 'ريال يمني (YER)' },
    { value: 'USD', label: 'دولار أمريكي (USD)' },
    { value: 'SAR', label: 'ريال سعودي (SAR)' },
  ];

  const itemOptions = (itemsData?.items ?? []).map((item) => ({
    value: String(item.id),
    label: item.name,
  }));

  const unitOptions = (unitsData ?? []).map((unit) => ({
    value: String(unit.id),
    label: unit.name,
  }));

  async function onSubmit(data: CreateQuotationFormData) {
    await updateMutation.mutateAsync({ id: numericId, data });
    navigate(`/procurement/quotations/${numericId}`);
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
      <Page title="" onBack={() => navigate('/procurement/quotations')}>
        <EmptyState message="عرض السعر غير موجود" />
      </Page>
    );
  }

  if (detail.status !== 'Draft') {
    return <Page title="" loading>{null}</Page>;
  }

  return (
    <Page
      title={`تعديل عرض السعر ${detail.quotationNumber}`}
      description="تحديث بيانات عرض السعر وبنوده"
      maxWidth="full"
      onBack={() => navigate(`/procurement/quotations/${numericId}`)}
      actions={
        <div className="flex gap-2">
          <Button variant="ghost" type="button" onClick={() => navigate(`/procurement/quotations/${numericId}`)}>
            إلغاء
          </Button>
          <Button variant="primary" type="submit" form="quotation-form" loading={updateMutation.isPending}>
            حفظ
          </Button>
        </div>
      }
    >
      <QuotationForm
        constrainHeader
        formId="quotation-form"
        showActions={false}
        initialData={detail}
        onSubmit={onSubmit}
        onCancel={() => navigate(`/procurement/quotations/${numericId}`)}
        isPending={updateMutation.isPending}
        supplierOptions={supplierOptions}
        currencyOptions={currencyOptions}
        itemOptions={itemOptions}
        unitOptions={unitOptions}
      />
    </Page>
  );
}
