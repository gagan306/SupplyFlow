import { Suspense } from 'react';
import { BrowserRouter, Navigate, Route, Routes } from 'react-router-dom';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { AuthProvider, useAuth } from '@/shared/auth/AuthContext';
import { LoadingState } from '@/shared/ui/UiPrimitives';
import { LoginPage } from '@/modules/auth';
import { strings } from '@/content/strings';
import { REGISTERED_MODULES } from './moduleRegistry';
import { AppShell } from './AppShell';

const queryClient = new QueryClient({
  defaultOptions: {
    queries: {
      retry: 1,
      staleTime: 20_000,
    },
  },
});

function AuthenticatedApp() {
  const { session, isLoading, hasPermission, isModuleEnabled } = useAuth();

  if (isLoading) {
    return (
      <div className="flex min-h-screen items-center justify-center bg-slate-50 p-6">
        <LoadingState label={strings.app.openingWorkspace} />
      </div>
    );
  }

  if (!session) {
    return <LoginPage />;
  }

  const accessibleModules = REGISTERED_MODULES.filter(
    (m) => isModuleEnabled(m.moduleKey) && hasPermission(m.requiredPermission)
  );

  return (
    <AppShell modules={accessibleModules}>
      <Suspense fallback={<LoadingState label={strings.app.loadingPage} />}>
        <Routes>
          <Route path="/" element={<Navigate to="/dashboard" replace />} />
          {accessibleModules.map((mod) => {
            const ModComponent = mod.Component;
            return <Route key={mod.id} path={mod.path} element={<ModComponent />} />;
          })}
          <Route path="*" element={<Navigate to="/dashboard" replace />} />
        </Routes>
      </Suspense>
    </AppShell>
  );
}

export function App() {
  return (
    <QueryClientProvider client={queryClient}>
      <AuthProvider>
        <BrowserRouter>
          <AuthenticatedApp />
        </BrowserRouter>
      </AuthProvider>
    </QueryClientProvider>
  );
}

export default App;
