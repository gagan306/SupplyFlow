import { lazy } from 'react';
import type { FrontendModuleDefinition } from '@/shared/modules/moduleTypes';
import { strings } from '@/content/strings';

export const notificationsModule: FrontendModuleDefinition = {
  id: 'notifications',
  moduleKey: 'Notifications',
  label: strings.nav.notifications.label,
  path: '/notifications',
  description: strings.nav.notifications.description,
  requiredPermission: 'Notifications.Read',
  navOrder: 9,
  iconName: 'notifications',
  Component: lazy(() => import('./NotificationsPage')),
};
