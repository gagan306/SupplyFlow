import type { ComponentType, LazyExoticComponent } from 'react';

export interface FrontendModuleDefinition {
  id: string;
  moduleKey: string;
  label: string;
  path: string;
  description: string;
  requiredPermission?: string;
  navOrder: number;
  iconName:
    | 'dashboard'
    | 'organization'
    | 'catalog'
    | 'barcode'
    | 'stock'
    | 'assets'
    | 'loans'
    | 'requests'
    | 'notifications'
    | 'audit';
  Component: LazyExoticComponent<ComponentType>;
}
