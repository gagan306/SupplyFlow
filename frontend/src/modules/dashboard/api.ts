import { useQuery } from '@tanstack/react-query';
import { apiRequest } from '@/shared/api/httpClient';

export interface DashboardActionItem {
  id: string;
  category: string;
  title: string;
  subtitle: string;
  severity: string;
  targetModule: string;
}

export interface RoleDashboardData {
  role: string;
  organizationId: number | null;
  activeUnitPath: string | null;
  enabledModules: Record<string, boolean>;
  organization: {
    totalOrganizations: number;
    totalUnits: number;
    totalLocations: number;
    storeLocations: number;
  } | null;
  catalog: {
    totalItems: number;
    consumableItems: number;
    reusableItems: number;
    suppliersCount: number;
    categoriesCount: number;
  } | null;
  barcode: {
    totalCodes: number;
    qrCodes: number;
    code128Codes: number;
    labelBatches: number;
  } | null;
  stock: {
    totalOnHandQty: number;
    totalReservedQty: number;
    totalAvailableQty: number;
    lowStockItemsCount: number;
    recentMovementsCount: number;
  } | null;
  assets: {
    totalAssets: number;
    availableAssets: number;
    checkedOutAssets: number;
    inTransitAssets: number;
    maintenanceAssets: number;
  } | null;
  loans: {
    openLoansCount: number;
    overdueLoansCount: number;
    myOpenLoansCount: number;
    activeReservationsCount: number;
  } | null;
  requests: {
    pendingApprovalCount: number;
    draftOrSubmittedCount: number;
    inTransitShipmentsCount: number;
    escalatedCount: number;
  } | null;
  notifications: {
    unreadCount: number;
    activeConversationsCount: number;
  } | null;
  audit: {
    totalAuditEventsLast24h: number;
    pendingOutboxMessages: number;
  } | null;
  actionQueue: DashboardActionItem[];
  generatedAtUtc: string;
}

export function useRoleDashboard() {
  return useQuery({
    queryKey: ['dashboard-summary'],
    queryFn: () => apiRequest<RoleDashboardData>('/api/v1/dashboard/summary'),
  });
}
