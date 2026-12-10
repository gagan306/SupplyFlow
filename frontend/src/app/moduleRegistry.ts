import type { FrontendModuleDefinition } from '@/shared/modules/moduleTypes';
import { dashboardModule } from '@/modules/dashboard';
import { organizationModule } from '@/modules/organization';
import { catalogModule } from '@/modules/catalog';
import { barcodeModule } from '@/modules/barcode';
import { stockModule } from '@/modules/stock';
import { assetsModule } from '@/modules/assets';
import { loansModule } from '@/modules/loans';
import { requestsModule } from '@/modules/requests';
import { notificationsModule } from '@/modules/notifications';
import { auditModule } from '@/modules/audit';

export const REGISTERED_MODULES: FrontendModuleDefinition[] = [
  dashboardModule,
  organizationModule,
  catalogModule,
  barcodeModule,
  stockModule,
  assetsModule,
  loansModule,
  requestsModule,
  notificationsModule,
  auditModule,
].sort((a, b) => a.navOrder - b.navOrder);
