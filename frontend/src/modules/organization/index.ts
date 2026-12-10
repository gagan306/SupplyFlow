import { lazy } from 'react';
import type { FrontendModuleDefinition } from '@/shared/modules/moduleTypes';
import { strings } from '@/content/strings';

export const organizationModule: FrontendModuleDefinition = {
  id: 'organization',
  moduleKey: 'Organization',
  label: strings.nav.organization.label,
  path: '/organization',
  description: strings.nav.organization.description,
  requiredPermission: 'Org.Read',
  navOrder: 2,
  iconName: 'organization',
  Component: lazy(() => import('./OrganizationPage')),
};
