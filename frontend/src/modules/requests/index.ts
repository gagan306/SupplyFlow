import { lazy } from 'react';
import type { FrontendModuleDefinition } from '@/shared/modules/moduleTypes';
import { strings } from '@/content/strings';

export const requestsModule: FrontendModuleDefinition = {
  id: 'requests',
  moduleKey: 'Requests',
  label: strings.nav.requests.label,
  path: '/requests',
  description: strings.nav.requests.description,
  requiredPermission: 'Requests.Read',
  navOrder: 8,
  iconName: 'requests',
  Component: lazy(() => import('./RequestsPage')),
};
