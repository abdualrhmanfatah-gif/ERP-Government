import type { ReactNode } from 'react';
import { Card } from './Card';
import { Grid } from './Grid';

interface DetailSectionProps {
  title: string;
  children: ReactNode;
}

/**
 * Compact-density detail card: section heading + content-aware field grid.
 * Height follows the fields it holds; no forced equal-height cards.
 */
export function DetailSection({ title, children }: DetailSectionProps) {
  return (
    <Card padding="compact">
      <h2 className="text-label-md mb-2 text-[var(--color-on-surface)]">{title}</h2>
      <Grid columns="auto" gap="sm">
        {children}
      </Grid>
    </Card>
  );
}
