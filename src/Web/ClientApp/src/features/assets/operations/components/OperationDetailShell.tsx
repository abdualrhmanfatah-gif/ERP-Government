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
  summaryFields?: SummaryField[];
  /** Optional custom summary region. When provided it replaces the default field grid. */
  summary?: ReactNode;
  extraActions?: ReactNode;
  /** Overrides the default detail title (e.g. edit routes). */
  title?: string;
  /** Overrides the default back target (the type's list route). */
  onBack?: () => void;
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
  summary,
  extraActions,
  title,
  onBack,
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
      title={title ?? `${config.detailTitle} — ${operationNumber}`}
      description={`تاريخ العملية: ${operationDate}`}
      maxWidth="full"
      onBack={onBack ?? (() => navigate(config.routeBase))}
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
      <div className="flex flex-col gap-[var(--density-compact-section-spacing)]">
        <Card padding="md">
          {summary ? (
            summary
          ) : (
            <dl className="grid grid-cols-1 gap-x-[var(--density-compact-section-spacing)] gap-y-[var(--density-compact-field-gap)] sm:grid-cols-2 lg:grid-cols-4">
              {(summaryFields ?? []).map((field) => (
                <div
                  key={field.label}
                  className={cn(
                    'flex flex-col gap-1',
                    // Wide fields take half a row so they fill the remaining cells
                    // instead of forcing an almost-empty row of their own.
                    field.span === 'full' && 'sm:col-span-2',
                  )}
                >
                  <dt className="text-label-sm text-[var(--color-on-surface-variant)]">{field.label}</dt>
                  <dd className="text-body-md text-[var(--color-on-surface)]">{field.value}</dd>
                </div>
              ))}
            </dl>
          )}
        </Card>
        {children}
      </div>
    </Page>
  );
}
