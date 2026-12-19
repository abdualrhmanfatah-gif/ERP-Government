import { FileType, Table2 } from 'lucide-react';
import { Button } from '@/components/ui';

type ReportExportActionsProps = {
  disabled?: boolean;
  onExport: (format: 'xlsx' | 'pdf') => void;
};

export function ReportExportActions({ disabled, onExport }: ReportExportActionsProps) {
  return (
    <div className="flex flex-wrap items-center gap-2 print:hidden">
      <Button variant="outline" size="sm" disabled={disabled} onClick={() => onExport('xlsx')}>
        <Table2 size={16} className="ms-1" />
        تصدير Excel
      </Button>
      <Button variant="outline" size="sm" disabled={disabled} onClick={() => onExport('pdf')}>
        <FileType size={16} className="ms-1" />
        تصدير PDF
      </Button>
    </div>
  );
}
