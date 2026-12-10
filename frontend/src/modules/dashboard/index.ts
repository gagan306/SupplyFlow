import { lazy } from 'react';
import type { FrontendModuleDefinition } from '@/shared/modules/moduleTypes';
import { strings } from '@/content/strings';

export const dashboardModule: FrontendModuleDefinition = {
  id: 'dashboard',
  moduleKey: 'Identity',
  label: strings.nav.home.label,
  path: '/dashboard',
  description: strings.nav.home.description,
  navOrder: 1,
  iconName: 'dashboard',
  Component: lazy(() => import('./DashboardPage')),
};
