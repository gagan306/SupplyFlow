import { useEffect, useState, type FormEvent } from 'react';
import { KeyRound } from 'lucide-react';
import { useAuth } from '@/shared/auth/AuthContext';
import { apiRequest } from '@/shared/api/httpClient';
import { ErrorBanner } from '@/shared/ui/UiPrimitives';
import { strings } from '@/content/strings';

interface DemoAccount {
  role: string;
  email: string;
  scope: string;
  hint: string;
}

export function LoginPage() {
  const { login } = useAuth();
  const [email, setEmail] = useState(import.meta.env.DEV ? 'manager.bagmati@horizon.local' : '');
  const [password, setPassword] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);
  const [demoAccounts, setDemoAccounts] = useState<DemoAccount[]>([]);

  useEffect(() => {
    if (!import.meta.env.DEV) return;
    apiRequest<DemoAccount[]>('/api/v1/auth/demo-accounts')
      .then(setDemoAccounts)
      .catch(() => setDemoAccounts([]));
  }, []);

  async function handleSubmit(e: FormEvent) {
    e.preventDefault();
    setError(null);
    setSubmitting(true);
    try {
      await login(email, password);
    } catch {
      setError(strings.auth.signInFailed);
    } finally {
      setSubmitting(false);
    }
  }

  async function quickLogin(targetEmail: string) {
    if (!import.meta.env.DEV) return;
    setEmail(targetEmail);
    setError(null);
    setSubmitting(true);
    try {
      await login(targetEmail, 'SupplyFlow!2026');
    } catch {
      setError(strings.auth.signInFailed);
    } finally {
      setSubmitting(false);
    }
  }

  return (
    <div className="min-h-screen bg-slate-950 text-slate-100 lg:grid lg:grid-cols-12">
      <div className="relative flex flex-col justify-between overflow-hidden bg-gradient-to-br from-slate-900 via-slate-900 to-teal-950 p-8 lg:col-span-6 lg:p-12">
        <div className="relative">
          <h1 className="mt-6 font-display text-3xl font-extrabold tracking-tight text-white sm:text-4xl">
            {strings.auth.heroTitle}
          </h1>
          <p className="mt-3 max-w-lg text-sm leading-relaxed text-slate-300">
            {strings.auth.heroSubtitle}
          </p>
        </div>
      </div>

      <div className="flex items-center justify-center bg-slate-50 p-6 text-slate-900 sm:p-10 lg:col-span-6">
        <div className="w-full max-w-lg space-y-6">
          <div>
            <h2 className="font-display text-2xl font-bold text-slate-900">
              {strings.auth.signInTitle}
            </h2>
            <p className="mt-1 text-sm text-slate-600">{strings.auth.signInHelp}</p>
          </div>

          {error && <ErrorBanner message={error} />}

          <form
            onSubmit={handleSubmit}
            className="space-y-4 rounded-2xl border border-slate-200 bg-white p-6 shadow-xs"
          >
            <div>
              <label className="block text-sm font-medium text-slate-700">
                {strings.auth.emailLabel}
              </label>
              <input
                type="email"
                required
                value={email}
                onChange={(e) => setEmail(e.target.value)}
                className="mt-1.5 w-full rounded-lg border border-slate-300 px-3.5 py-2.5 text-sm text-slate-900 outline-none focus:border-teal-600 focus:ring-2 focus:ring-teal-500/20"
                placeholder={strings.auth.emailPlaceholder}
              />
            </div>

            <div>
              <label className="block text-sm font-medium text-slate-700">
                {strings.auth.passwordLabel}
              </label>
              <input
                type="password"
                required
                value={password}
                onChange={(e) => setPassword(e.target.value)}
                className="mt-1.5 w-full rounded-lg border border-slate-300 px-3.5 py-2.5 text-sm text-slate-900 outline-none focus:border-teal-600 focus:ring-2 focus:ring-teal-500/20"
              />
            </div>

            <button
              type="submit"
              disabled={submitting}
              className="flex w-full items-center justify-center gap-2 rounded-lg bg-slate-900 px-4 py-2.5 text-sm font-semibold text-white transition hover:bg-teal-700 disabled:opacity-50"
            >
              <KeyRound className="h-4 w-4" />
              {submitting ? strings.auth.signingInButton : strings.auth.signInButton}
            </button>
          </form>

          {import.meta.env.DEV && demoAccounts.length > 0 && (
            <div className="rounded-2xl border border-slate-200 bg-white p-5 shadow-xs">
              <div className="flex items-center justify-between">
                <span className="text-xs font-semibold text-slate-600">
                  {strings.auth.devQuickLoginTitle}
                </span>
                <span className="text-xs text-slate-500">{strings.auth.devPasswordNote}</span>
              </div>
              <div className="mt-3 grid gap-2 sm:grid-cols-2">
                {demoAccounts.map((acc) => {
                  const mapped = strings.auth.devAccountLabels[acc.role];
                  return (
                    <button
                      key={acc.email}
                      type="button"
                      disabled={submitting}
                      onClick={() => void quickLogin(acc.email)}
                      className="group rounded-xl border border-slate-200 bg-slate-50/70 p-2.5 text-left transition hover:border-teal-500 hover:bg-teal-50/50"
                    >
                      <div className="text-xs font-bold text-slate-900 group-hover:text-teal-800">
                        {mapped?.title ?? acc.role}
                      </div>
                      <div className="truncate text-xs font-medium text-teal-700">{acc.scope}</div>
                      <div className="mt-0.5 truncate text-xs text-slate-500">
                        {mapped?.hint ?? acc.hint}
                      </div>
                    </button>
                  );
                })}
              </div>
            </div>
          )}
        </div>
      </div>
    </div>
  );
}
