import { useState, type FormEvent } from 'react';
import { useNavigate, useLocation, Link } from 'react-router-dom';
import { useAuth } from '../../shared/hooks/useAuth';
import { Page } from '@/components/ui';
import { Input } from '@/components/ui/Input';
import { Button } from '@/components/ui/Button';
import { notify } from '@/features/notifications/notify';

const REMEMBERED_EMAIL_KEY = 'erp_remembered_email';

function getRememberedEmail(): string {
  try {
    return localStorage.getItem(REMEMBERED_EMAIL_KEY) ?? '';
  } catch {
    return '';
  }
}

function saveRememberedEmail(email: string): void {
  try {
    localStorage.setItem(REMEMBERED_EMAIL_KEY, email);
  } catch {
    // Remembering the email is optional; login should still work if storage is unavailable.
  }
}

function clearRememberedEmail(): void {
  try {
    localStorage.removeItem(REMEMBERED_EMAIL_KEY);
  } catch {
    // Ignore unavailable browser storage.
  }
}

export function LoginPage() {
  const [email, setEmail] = useState(getRememberedEmail);
  const [rememberEmail, setRememberEmail] = useState(() => getRememberedEmail() !== '');
  const [password, setPassword] = useState('');
  const [error, setError] = useState('');
  const [loading, setLoading] = useState(false);
  const { login } = useAuth();
  const navigate = useNavigate();
  const location = useLocation();

  const handleSubmit = async (e: FormEvent) => {
    e.preventDefault();
    setError('');
    setLoading(true);
    try {
      await login(email, password);
      const queryReturn = new URLSearchParams(location.search).get('return');
      const safeQueryReturn =
        queryReturn && queryReturn.startsWith('/') && !queryReturn.startsWith('//')
          ? queryReturn
          : null;
      const returnUrl = (location.state as { returnUrl?: string })?.returnUrl
        ?? safeQueryReturn
        ?? '/';
      notify({ type: 'success', title: 'تم تسجيل الدخول بنجاح' });
      navigate(returnUrl, { replace: true });
    } catch {
      setError('بريد إلكتروني أو كلمة مرور غير صحيحة');
    } finally {
      setLoading(false);
    }
  };

  return (
    <Page title="تسجيل الدخول" description="أدخل بياناتك للوصول إلى النظام" maxWidth="sm">
      <div className="bg-[var(--color-surface-container-low)] rounded-2xl border border-[var(--color-border-container)] shadow-lg p-8">
        {error ? (
          <div role="alert" className="p-3 bg-[var(--color-error-container)] rounded-lg text-sm text-[var(--color-on-error-container)] mb-6 text-center border border-[color-mix(in_srgb,var(--color-error)_20%,transparent)]">
            {error}
          </div>
        ) : null}

        <form onSubmit={handleSubmit} className="space-y-5" aria-label="تسجيل الدخول" autoComplete="on">
          <Input
            label="البريد الإلكتروني"
            type="email"
            autoComplete="username"
            value={email}
            onChange={(e) => {
              const nextEmail = e.target.value;
              setEmail(nextEmail);
              setError('');
              if (rememberEmail) saveRememberedEmail(nextEmail);
            }}
            required
            disabled={loading}
          />
          <Input
            label="كلمة المرور"
            type="password"
            autoComplete="current-password"
            value={password}
            onChange={(e) => { setPassword(e.target.value); setError(''); }}
            required
            disabled={loading}
          />
          <label className="flex min-h-11 items-center gap-2 text-sm text-[var(--color-on-surface)] cursor-pointer">
            <input
              type="checkbox"
              checked={rememberEmail}
              onChange={(e) => {
                const checked = e.target.checked;
                setRememberEmail(checked);
                if (checked) saveRememberedEmail(email);
                else clearRememberedEmail();
              }}
              className="size-4 accent-[var(--color-primary)] focus-visible:outline-2 focus-visible:outline-[var(--color-focus-ring)] focus-visible:outline-offset-2"
            />
            تذكّر البريد الإلكتروني
          </label>
          <Button
            type="submit"
            variant="primary"
            loading={loading}
            disabled={loading}
            className="w-full h-11 text-base"
          >
            تسجيل الدخول
          </Button>
        </form>

        <div className="mt-6 pt-5 border-t border-[var(--color-border-container)] text-center">
          <p className="text-sm text-[var(--color-on-surface-variant)]">
            ليس لديك حساب؟{' '}
            <Link to="/register" className="text-[var(--color-primary)] font-medium hover:underline">
              إنشاء حساب
            </Link>
          </p>
        </div>
      </div>
    </Page>
  );
}
