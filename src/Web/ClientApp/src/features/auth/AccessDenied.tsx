export function AccessDenied({ message }: { message?: string }) {
  return (
    <div className="p-6 text-center">
      <p className="text-sm text-[var(--color-on-surface-variant)]">
        {message ?? 'غير مصرح بالوصول'}
      </p>
    </div>
  );
}
