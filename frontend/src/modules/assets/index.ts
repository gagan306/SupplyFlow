import { lazy } from 'react';
import type { FrontendModuleDefinition } from '@/shared/modules/moduleTypes';
import { strings } from '@/content/strings';

export const assetsModule: FrontendModuleDefinition = {
  id: 'assets',
  moduleKey: 'Assets',
  label: strings.nav.assets.label,
  path: '/assets',
  description: strings.nav.assets.description,
  requiredPermission: 'Assets.Read',
  navOrder: 6,
  iconName: 'assets',
  Component: lazy(() => import('./AssetsPage')),
};
