import { FilterSelect } from '@/components/ui';

interface ReportAccountLevelSelectProps {
  value: number;
  onChange: (level: number) => void;
  className?: string;
}

export function ReportAccountLevelSelect({ value, onChange, className }: ReportAccountLevelSelectProps) {
  return (
    <FilterSelect
      label="مستوى الحسابات"
      value={String(value)}
      onChange={(level) => onChange(Number(level))}
      className={className}
      options={[
        { value: '1', label: 'المستوى الأول' },
        { value: '2', label: 'المستوى الثاني' },
        { value: '3', label: 'المستوى الثالث' },
      ]}
      placeholder="اختر مستوى الحسابات"
    />
  );
}
