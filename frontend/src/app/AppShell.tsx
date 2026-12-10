import { useState, type ReactNode } from 'react';
import { NavLink } from 'react-router-dom';
import { useQueryClient } from '@tanstack/react-query';
import {
  Bell,
  Boxes,
  Building2,
  ClipboardCheck,
  FileSearch,
  KeyRound,
  Laptop,
  LayoutDashboard,
  LogOut,
  Menu,
  Package,
  QrCode,
  Shield,
  X,
} from 'lucide-react';
import { useAuth } from '@/shared/auth/AuthContext';
import type { FrontendModuleDefinition } from '@/shared/modules/moduleTypes';
import { strings } from '@/content/strings';

const iconMap: Record<FrontendModuleDefinition['iconName'], typeof LayoutDashboard> = {
  dashboard: LayoutDashboard,
  organization: Building2,
  catalog: Package,
  barcode: QrCode,
  stock: Boxes,
  assets: Laptop,
  loans: KeyRound,
  requests: ClipboardCheck,
  notifications: Bell,
  audit: FileSearch,
};

export function AppShell({
  modules,
  children,
}: {
  modules: FrontendModuleDefinition[];
  children: ReactNode;
}) {
  const { session, logout, switchUnitContext } = useAuth();
  const qc = useQueryClient();
  const [sidebarOpen, setSidebarOpen] = useState(false);

  if (!session) return null;

  const navContent = (
    <div className="flex h-full flex-col bg-slate-950 text-slate-200">
      <div className="flex items-center justify-between border-b border-slate-800 px-5 py-4">
        <div className="flex items-center gap-2.5">
          <div className="flex h-8 w-8 items-center justify-center rounded-lg bg-teal-600 text-white shadow-sm">
            <Shield className="h-4 w-4" />
          </div>
          <div className="font-display text-sm font-extrabold tracking-tight text-white">
            {strings.app.brandName}
          </div>
        </div>
        <button
          type="button"
          aria-label={strings.app.closeMenu}
          onClick={() => setSidebarOpen(false)}
          className="rounded-lg p-1 text-slate-400 hover:text-white lg:hidden"
        >
          <X className="h-5 w-5" />
        </button>
      </div>

      <div className="border-b border-slate-800/80 px-4 py-3">
        <div className="text-xs font-medium text-slate-400">{strings.app.activeOrgLabel}</div>
        <div className="mt-0.5 truncate text-xs font-bold text-white">
          {session.organizationName ||
            (session.isPlatformAdmin ? strings.app.allOrgsLabel : strings.app.noBranchSelected)}
        </div>
        {session.activeUnitName && (
          <div className="mt-1 truncate text-xs text-slate-400">{session.activeUnitName}</div>
        )}
      </div>

      <nav className="flex-1 space-y-1 overflow-y-auto px-3 py-4">
        {modules.map((mod) => {
          const Icon = iconMap[mod.iconName];
          return (
            <NavLink
              key={mod.id}
              to={mod.path}
              onClick={() => setSidebarOpen(false)}
              className={({ isActive }) =>
                `flex items-center gap-3 rounded-xl px-3 py-2.5 text-sm font-medium transition ${
                  isActive
                    ? 'bg-teal-600/20 text-teal-300 ring-1 ring-teal-500/30'
                    : 'text-slate-400 hover:bg-slate-900 hover:text-white'
                }`
              }
            >
              <Icon className="h-4 w-4 shrink-0" />
              <span className="truncate">{mod.label}</span>
            </NavLink>
          );
        })}
      </nav>

      <div className="border-t border-slate-800 p-4">
        <div className="flex items-center justify-between gap-2">
          <div className="min-w-0">
            <div className="truncate text-xs font-bold text-white">{session.fullName}</div>
            <div className="truncate text-xs text-slate-400">
              {session.activeUnitName || session.organizationName || strings.app.allOrgsLabel}
            </div>
          </div>
          <button
            type="button"
            onClick={() => void logout()}
            className="inline-flex items-center gap-1.5 rounded-lg border border-slate-800 px-2.5 py-1.5 text-xs font-medium text-slate-300 transition hover:border-rose-500/40 hover:bg-rose-500/10 hover:text-rose-300"
          >
            <LogOut className="h-4 w-4" />
            <span>{strings.app.signOut}</span>
          </button>
        </div>
      </div>
    </div>
  );

  return (
    <div className="flex min-h-screen bg-slate-50">
      <aside className="hidden w-64 shrink-0 lg:block">{navContent}</aside>

      {sidebarOpen && (
        <div className="fixed inset-0 z-50 flex lg:hidden">
          <div
            className="fixed inset-0 bg-slate-950/60 backdrop-blur-xs"
            onClick={() => setSidebarOpen(false)}
          />
          <aside className="relative z-10 w-64">{navContent}</aside>
        </div>
      )}

      <div className="flex min-w-0 flex-1 flex-col">
        <header className="sticky top-0 z-20 flex flex-wrap items-center justify-between gap-3 border-b border-slate-200 bg-white/90 px-4 py-3 backdrop-blur-md sm:px-6">
          <div className="flex items-center gap-3">
            <button
              type="button"
              aria-label={strings.app.openMenu}
              onClick={() => setSidebarOpen(true)}
              className="rounded-lg border border-slate-200 p-2 text-slate-700 lg:hidden"
            >
              <Menu className="h-4 w-4" />
            </button>
            <div className="flex flex-wrap items-center gap-2 text-xs">
              <span className="font-medium text-slate-700">
                {session.organizationName ?? strings.app.allOrgsLabel}
              </span>
              {session.activeUnitName && (
                <>
                  <span className="text-slate-400">/</span>
                  <span className="font-semibold text-teal-800">{session.activeUnitName}</span>
                </>
              )}
            </div>
          </div>

          <div className="flex items-center gap-3">
            {session.unitAccess.length > 1 && (
              <select
                value={`${session.organizationId ?? ''}:${session.activeOrgUnitId ?? ''}`}
                onChange={(e) => {
                  const [o, u] = e.target.value.split(':');
                  void switchUnitContext(o ? Number(o) : null, u ? Number(u) : null).then(() =>
                    qc.invalidateQueries()
                  );
                }}
                className="rounded-lg border border-slate-200 bg-slate-50 px-2.5 py-1.5 text-xs font-medium text-slate-700"
              >
                {session.unitAccess.map((ua) => (
                  <option
                    key={`${ua.organizationId}:${ua.orgUnitId}:${ua.roleName}`}
                    value={`${ua.organizationId}:${ua.orgUnitId}`}
                  >
                    {ua.unitName}
                  </option>
                ))}
              </select>
            )}
          </div>
        </header>

        <main className="mx-auto w-full max-w-7xl flex-1 p-4 sm:p-6 lg:p-8">{children}</main>
      </div>
    </div>
  );
}
