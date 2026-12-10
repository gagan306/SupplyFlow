import { lazy } from 'react';
import type { FrontendModuleDefinition } from '@/shared/modules/moduleTypes';
import { strings } from '@/content/strings';

export const stockModule: FrontendModuleDefinition = {
  id: 'stock',
  moduleKey: 'Stock',
  label: strings.nav.stock.label,
  path: '/stock',
  description: strings.nav.stock.description,
  requiredPermission: 'Stock.Read',
  navOrder: 5,
  iconName: 'stock',
  Component: lazy(() => import('./StockPage')),
};
