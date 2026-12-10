import type { ReactNode } from 'react';
import { useNavigate } from 'react-router-dom';
import { cn } from '@/lib/utils';
import { Card } from '@/components/ui/Card';
import { Page } from '@/components/ui/Page';
import type { OperationType } from '../../shared/status';
import { configFor } from '../shared/config';
import { LifecycleActions } from './LifecycleActions';
import { OperationStatusPair } from './OperationStatusBadges';

export interface SummaryField {
  label: string;
  value: ReactNode;
  /** 'full' spans the whole summary row — for long text such as notes. */
  span?: 'full';
}

interface OperationDetailShellProps {
  type: OperationType;
  assetOperationId: number;
  operationNumber: string;
  status: string;
  operationDate: string;
  rowVersion: string;
  processingState?: string;
  reviewedAt?: string;
  summaryFields: SummaryField[];
  extraActions?: ReactNode;
  onChanged?: () => void;
  disabledReason?: string;
  loading?: boolean;
  error?: string;
  onRetry?: () => void;
  children: ReactNode;
}

/**
 * The shared detail recipe (contracts/ui.md §3.6): header + summary card +
 * lifecycle actions. Each type supplies its own summary fields and line area.
 */
export function OperationDetailShell({
  type,
  assetOperationId,
  operationNumber,
  status,
  operationDate,
  rowVersion,
  processingState,
  reviewedAt,
  summaryFields,
  extraActions,
  onChanged,
  disabledReason,
  loading,
  error,
  onRetry,
  children,
}: OperationDetailShellProps) {
  const navigate = useNavigate();
  const config = configFor(type);

  return (
    <Page
      title={`${config.detailTitle} — ${operationNumber}`}
      description={config.listTitle}
      maxWidth="full"
      onBack={() => navigate(config.routeBase)}
      loading={loading}
      error={error}
      onRetry={onRetry}
      toolbar={<OperationStatusPair status={status} processingState={processingState} />}
      actions={
        <div className="flex flex-wrap items-center gap-2">
          {extraActions}
          <LifecycleActions
            type={type}
            assetOperationId={assetOperationId}
            status={status}
            rowVersion={rowVersion}
            processingState={processingState}
            reviewedAt={reviewedAt}
            onChanged={onChanged}
            disabledReason={disabledReason}
          />
        </div>
      }
    >
      <Card padding="md">
        <dl className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-4">
          <div className="flex flex-col gap-1">
            <dt className="text-label-sm text-[var(--color-on-surface-variant)]">رقم العملية</dt>
            <dd dir="ltr" className="text-start font-mono tabular-nums text-body-md text-[var(--color-on-surface)]">
              {operationNumber}
            </dd>
          </div>
          <div className="flex flex-col gap-1">
            <dt className="text-label-sm text-[var(--color-on-surface-variant)]">تاريخ العملية</dt>
            <dd className="text-body-md text-[var(--color-on-surface)]">{operationDate}</dd>
          </div>
          {summaryFields.map((field) => (
            <div
              key={field.label}
              className={cn(
                'flex flex-col gap-1',
                field.span === 'full' && 'sm:col-span-2 lg:col-span-4',
              )}
            >
              <dt className="text-label-sm text-[var(--color-on-surface-variant)]">{field.label}</dt>
              <dd className="text-body-md text-[var(--color-on-surface)]">{field.value}</dd>
            </div>
          ))}
        </dl>
      </Card>
      {children}
    </Page>
  );
}
