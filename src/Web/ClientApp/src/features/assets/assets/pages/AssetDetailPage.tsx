import { useState } from 'react';
import { useParams, useNavigate } from 'react-router-dom';
import { Pencil, PowerOff } from 'lucide-react';
import { Page, Button, ConfirmDialog, EmptyState, StatusBadge, Badge, Tabs } from '@/components/ui';
import { useAssetById, useDeactivateAsset } from '../hooks/useAssets';
import { getAssetStatusBadge, getAssetRecognitionBadge } from '../../shared/status';
import { usePermission } from '@/shared/hooks/usePermission';
import { getQueryErrorMessage } from '@/shared/api/query-error';
import { handleLifecycleError } from '@/shared/api/result-to-ui';
import { AssetForm } from '../components/AssetForm';
import { AssetHistoryPanel } from '../../operations/components/AssetHistoryPanel';

export function AssetDetailPage() {
  const { id } = useParams<{ id: string }>();
  const navigate = useNavigate();
  const { data: asset, isLoading, error, refetch } = useAssetById(Number(id));
  const deactivateAsset = useDeactivateAsset();
  const prepareRegistration = usePermission('AssetRegistrations.Prepare');
  const [confirmDeactivate, setConfirmDeactivate] = useState(false);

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

  if (!asset) {
    return (
      <Page title="" onBack={() => navigate('/assets')}>
        <EmptyState message="الأصل غير موجود" />
      </Page>
    );
  }

  const badge = getAssetStatusBadge(asset.status);
  const recognitionBadge = getAssetRecognitionBadge(asset.status);
  const canDeactivate = ['Active', 'UnderMaintenance'].includes(asset.status);
  const canRegister = asset.status === 'Draft' && prepareRegistration.hasPermission;

  async function handleDeactivate() {
    if (!asset) return;
    try {
      await deactivateAsset.mutateAsync({ id: asset.id, rowVersion: asset.rowVersion });
      setConfirmDeactivate(false);
    } catch (err) {
      handleLifecycleError(err);
    }
  }

  return (
    <Page
      title={asset.name}
      description={
        <span className="flex flex-wrap items-center gap-3">
          <span dir="ltr" className="tabular-nums">{asset.code}</span>
          <StatusBadge variant={badge.variant}>{badge.label}</StatusBadge>
          <StatusBadge variant={recognitionBadge.variant}>{recognitionBadge.label}</StatusBadge>
          <Badge variant={asset.isActive ? 'success' : 'default'}>
            {asset.isActive ? 'مُفعّل: نعم' : 'مُفعّل: لا'}
          </Badge>
        </span>
      }
      onBack={() => navigate('/assets')}
      maxWidth="full"
      actions={
        <div className="flex gap-2">
          <Button
            variant="primary"
            icon={<Pencil size={14} />}
            onClick={() => navigate(`/assets/${asset.id}/edit`)}
          >
            تعديل
          </Button>
          {canRegister && (
            <Button
              variant="primary"
              icon={<Pencil size={14} />}
              onClick={() => navigate(`/assets/registrations/create?assetId=${asset.id}`)}
            >
              تسجيل محاسبي
            </Button>
          )}
          {canDeactivate && (
            <Button
              variant="destructive"
              icon={<PowerOff size={14} />}
              onClick={() => setConfirmDeactivate(true)}
            >
              تعطيل
            </Button>
          )}
        </div>
      }
    >
      <Tabs
        defaultKey="details"
        tabs={[
          {
            key: 'details',
            label: 'بيانات الأصل',
            content: <AssetForm mode="detail" initialData={asset} />,
          },
          {
            key: 'history',
            label: 'سجل الحركات',
            content: (
              <AssetHistoryPanel assetId={asset.id} carryingValue={asset.valuation?.currentValue} />
            ),
          },
        ]}
      />

      <ConfirmDialog
        open={confirmDeactivate}
        onClose={() => setConfirmDeactivate(false)}
        title="تعطيل الأصل"
        message={`هل أنت متأكد من تعطيل الأصل "${asset.name}"؟`}
        confirmLabel="تعطيل"
        onConfirm={handleDeactivate}
        destructive
        loading={deactivateAsset.isPending}
      />
    </Page>
  );
}
