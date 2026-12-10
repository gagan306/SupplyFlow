import { lazy } from 'react';
import type { FrontendModuleDefinition } from '@/shared/modules/moduleTypes';
import { strings } from '@/content/strings';

export const auditModule: FrontendModuleDefinition = {
  id: 'audit',
  moduleKey: 'Audit',
  label: strings.nav.audit.label,
  path: '/audit',
  description: strings.nav.audit.description,
  requiredPermission: 'Audit.Read',
  navOrder: 10,
  iconName: 'audit',
  Component: lazy(() => import('./AuditPage')),
};
