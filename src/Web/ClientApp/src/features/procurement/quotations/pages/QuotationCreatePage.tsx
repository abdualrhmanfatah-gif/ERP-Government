import { useNavigate } from 'react-router-dom';
import { Page, Button } from '@/components/ui';
import { useCreateQuotation } from '../hooks/useQuotations';
import { usePartiesList } from '@/features/parties/hooks/useParties';
import { PartyType } from '@/features/parties/shared/types';
import { useUnitsList } from '@/features/inventory/units/hooks/useUnits';
import { useItemsList } from '@/features/inventory/items/hooks/useItems';
import { QuotationForm } from '../components/QuotationForm';
import type { CreateQuotationFormData } from '../shared/schemas';

export default function QuotationCreatePage() {
  const navigate = useNavigate();
  const createMutation = useCreateQuotation();

  const { data: suppliersData, isLoading: suppliersLoading } = usePartiesList({ partyType: PartyType.Supplier });
  const { data: unitsData, isLoading: unitsLoading } = useUnitsList();
  const { data: itemsData, isLoading: itemsLoading } = useItemsList();

  const isLoading = suppliersLoading || unitsLoading || itemsLoading;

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
    const id = await createMutation.mutateAsync(data);
    navigate(`/procurement/quotations/${id}`);
  }

  return (
    <Page
      title="إنشاء عرض سعر"
      description="إضافة عرض سعر إلى دورة المشتريات"
      maxWidth="full"
      loading={isLoading}
      onBack={() => navigate('/procurement/quotations')}
      actions={
        <div className="flex gap-2">
          <Button variant="ghost" type="button" onClick={() => navigate('/procurement/quotations')}>
            إلغاء
          </Button>
          <Button variant="primary" type="submit" form="quotation-form" loading={createMutation.isPending}>
            إنشاء عرض السعر
          </Button>
        </div>
      }
    >
      <QuotationForm
        constrainHeader
        formId="quotation-form"
        showActions={false}
        onSubmit={onSubmit}
        onCancel={() => navigate('/procurement/quotations')}
        isPending={createMutation.isPending}
        supplierOptions={supplierOptions}
        currencyOptions={currencyOptions}
        itemOptions={itemOptions}
        unitOptions={unitOptions}
      />
    </Page>
  );
}
