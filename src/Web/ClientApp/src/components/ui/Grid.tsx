import type { ReactNode, CSSProperties } from 'react';
import { cn } from '@/lib/utils';

type GridColumns = 1 | 2 | 3 | 4 | 6 | 12;
type GridGap = 'xs' | 'sm' | 'md' | 'lg';
type Breakpoint = 'sm' | 'md' | 'lg' | 'xl';

interface ResponsiveColumns {
  base?: GridColumns;
  sm?: GridColumns;
  md?: GridColumns;
  lg?: GridColumns;
  xl?: GridColumns;
}

interface GridProps {
  /** Number = max columns on desktop (mobile stacks to 1). Object = explicit per-breakpoint.
   *  'auto' = content-aware tracks that follow the number of fields and available width. */
  columns?: GridColumns | ResponsiveColumns | 'auto';
  /** Breakpoint at which a numeric `columns` kicks in (default: md). */
  breakpoint?: Breakpoint;
  gap?: GridGap;
  align?: CSSProperties['alignItems'];
  className?: string;
  children: ReactNode;
}

const columnsMap: Record<GridColumns, string> = {
  1: 'grid-cols-1',
  2: 'grid-cols-2',
  3: 'grid-cols-3',
  4: 'grid-cols-4',
  6: 'grid-cols-6',
  12: 'grid-cols-12',
};

const gapMap: Record<GridGap, string> = {
  xs: 'gap-1',
  sm: 'gap-2',
  md: 'gap-4',
  lg: 'gap-6',
};

export function Grid({
  columns = 1,
  breakpoint = 'md',
  gap = 'md',
  align,
  className = '',
  children,
}: GridProps) {
  const parts: string[] = ['grid'];

  if (columns === 'auto') {
    // Auto-fit collapses unused tracks, so sections with fewer fields never
    // leave phantom columns; the minimum width keeps columns from collapsing
    // on small screens. Spacing value comes from the generated token scale.
    parts.push('grid-cols-[repeat(auto-fit,minmax(min(100%,theme(spacing.48)),1fr))]');
  } else if (typeof columns === 'number') {
    parts.push('grid-cols-1');
    if (columns > 1) parts.push(`${breakpoint}:grid-cols-${columns}`);
  } else {
    const c = columns as ResponsiveColumns;
    parts.push(columnsMap[c.base ?? 1]);
    if (c.sm) parts.push(`sm:${columnsMap[c.sm]}`);
    if (c.md) parts.push(`md:${columnsMap[c.md]}`);
    if (c.lg) parts.push(`lg:${columnsMap[c.lg]}`);
    if (c.xl) parts.push(`xl:${columnsMap[c.xl]}`);
  }

  const finalClasses = cn(parts.join(' '), gapMap[gap], className);
  return (
    <div className={finalClasses} style={{ alignItems: align }}>
      {children}
    </div>
  );
}

interface GridItemProps {
  /** Number of columns to span, or 'full' for the whole row. */
  span?: GridColumns | 'full';
  className?: string;
  children: ReactNode;
}

const spanMap: Record<GridColumns, string> = {
  1: 'col-span-1',
  2: 'col-span-2',
  3: 'col-span-3',
  4: 'col-span-4',
  6: 'col-span-6',
  12: 'col-span-12',
};

export function GridItem({ span, className = '', children }: GridItemProps) {
  const spanClass = span === 'full' ? 'col-span-full' : span ? spanMap[span] : '';
  return <div className={cn(spanClass, className)}>{children}</div>;
}
