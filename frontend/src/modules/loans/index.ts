import { lazy } from 'react';
import type { FrontendModuleDefinition } from '@/shared/modules/moduleTypes';
import { strings } from '@/content/strings';

export const loansModule: FrontendModuleDefinition = {
  id: 'loans',
  moduleKey: 'Loans',
  label: strings.nav.loans.label,
  path: '/loans',
  description: strings.nav.loans.description,
  requiredPermission: 'Loans.ReadSelf',
  navOrder: 7,
  iconName: 'loans',
  Component: lazy(() => import('./LoansPage')),
};
