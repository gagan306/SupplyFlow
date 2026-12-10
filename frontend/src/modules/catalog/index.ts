import { lazy } from 'react';
import type { FrontendModuleDefinition } from '@/shared/modules/moduleTypes';
import { strings } from '@/content/strings';

export const catalogModule: FrontendModuleDefinition = {
  id: 'catalog',
  moduleKey: 'Catalog',
  label: strings.nav.catalog.label,
  path: '/catalog',
  description: strings.nav.catalog.description,
  requiredPermission: 'Catalog.Read',
  navOrder: 3,
  iconName: 'catalog',
  Component: lazy(() => import('./CatalogPage')),
};
