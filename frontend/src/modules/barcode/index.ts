import { lazy } from 'react';
import type { FrontendModuleDefinition } from '@/shared/modules/moduleTypes';
import { strings } from '@/content/strings';

export const barcodeModule: FrontendModuleDefinition = {
  id: 'barcode',
  moduleKey: 'Barcode',
  label: strings.nav.barcode.label,
  path: '/barcode',
  description: strings.nav.barcode.description,
  requiredPermission: 'Barcode.Read',
  navOrder: 4,
  iconName: 'barcode',
  Component: lazy(() => import('./BarcodePage')),
};
