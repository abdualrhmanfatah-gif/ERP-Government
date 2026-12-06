import { StatusBadge } from '@/components/ui/StatusBadge';
import {
  getDocumentStatusBadge,
  getProcessingStateBadge,
} from '../../shared/status';

interface StatusProps {
  status?: string | null;
  className?: string;
}

/** Document lifecycle badge only — never merged with the posting badge. */
export function DocumentStatusBadge({ status, className }: StatusProps) {
  const badge = getDocumentStatusBadge(status);
  return (
    <StatusBadge variant={badge.variant} className={className}>
      {badge.label}
    </StatusBadge>
  );
}

/** Posting/processing badge only. */
export function ProcessingStateBadge({ status, className }: StatusProps) {
  const badge = getProcessingStateBadge(status);
  return (
    <StatusBadge variant={badge.variant} className={className}>
      {badge.label}
    </StatusBadge>
  );
}

interface PairProps {
  status?: string | null;
  processingState?: string | null;
}

/** Two separate channels side by side; the document is Approved while posting may not be. */
export function OperationStatusPair({ status, processingState }: PairProps) {
  return (
    <span className="inline-flex flex-wrap items-center gap-1.5">
      <DocumentStatusBadge status={status} />
      {processingState && processingState !== 'Idle' ? (
        <ProcessingStateBadge status={processingState} />
      ) : null}
    </span>
  );
}
