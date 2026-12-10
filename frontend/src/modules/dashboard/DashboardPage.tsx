import { Link } from 'react-router-dom';
import { useQuery } from '@tanstack/react-query';
import {
  Activity,
  AlertTriangle,
  ArrowRight,
  Boxes,
  Building2,
  ClipboardCheck,
  Laptop,
  QrCode,
  ShieldAlert,
  TrendingUp,
} from 'lucide-react';
import { apiRequest } from '@/shared/api/httpClient';
import { useAuth } from '@/shared/auth/AuthContext';
import {
  ErrorBanner,
  LoadingState,
  MetricCard,
  ModuleHeader,
  Panel,
  StatusBadge,
  statusToneFor,
} from '@/shared/ui/UiPrimitives';
import { strings } from '@/content/strings';
import { useRoleDashboard } from './api';

interface ItemLookup {
  id: number;
  name: string;
  sku: string;
}

interface LocationLookup {
  id: number;
  name: string;
}

export default function DashboardPage() {
  const { session, hasPermission } = useAuth();
  const { data, isLoading, error } = useRoleDashboard();

  const itemsQuery = useQuery({
    queryKey: ['dashboard-items-lookup'],
    queryFn: () => apiRequest<ItemLookup[]>('/api/v1/catalog/items'),
    enabled: hasPermission('Catalog.Read'),
  });

  const locationsQuery = useQuery({
    queryKey: ['dashboard-locations-lookup'],
    queryFn: () => apiRequest<LocationLookup[]>('/api/v1/organizations/locations'),
    enabled: hasPermission('Org.Read'),
  });

  const role = data?.role || session?.activeRole || 'Staff';
  const subtitle =
    strings.home.subtitlesByRole[role] ?? strings.home.subtitlesByRole.Staff;

  if (isLoading) return <LoadingState label={strings.home.loading} />;
  if (error) return <ErrorBanner message={strings.home.loadError} />;
  if (!data) return null;

  const itemMap = new Map((itemsQuery.data ?? []).map((i) => [i.id, i]));
  const locationMap = new Map((locationsQuery.data ?? []).map((l) => [l.id, l.name]));

  function formatQueueTitle(category: string, title: string): string {
    if (category === 'Low Stock') {
      const match = /^Item #(\d+) at Location #(\d+)$/.exec(title);
      if (match) {
        const item = itemMap.get(Number(match[1]));
        const locName = locationMap.get(Number(match[2])) ?? strings.common.unknownStore;
        return `${item?.name ?? item?.sku ?? strings.common.unknownItem} • ${locName}`;
      }
    }
    if (category === 'Overdue Loan' || category === 'Active Loan') {
      return title.replace(/Asset #\d+\s*•\s*/, `${strings.home.categories.activeLoan} • `);
    }
    return title;
  }

  function mapCategoryLabel(category: string): string {
    switch (category) {
      case 'Tenant':
        return strings.home.categories.tenant;
      case 'Approval':
        return strings.home.categories.approval;
      case 'Overdue Loan':
        return strings.home.categories.lateLoan;
      case 'Active Loan':
        return strings.home.categories.activeLoan;
      case 'Low Stock':
        return strings.home.categories.lowStock;
      case 'Maintenance':
        return strings.home.categories.maintenance;
      case 'Alert':
        return strings.home.categories.alert;
      case 'Audit':
        return strings.home.categories.audit;
      default:
        return category;
    }
  }

  return (
    <div className="space-y-6">
      <ModuleHeader
        eyebrow={strings.home.title}
        title={strings.home.title}
        description={subtitle}
        actions={
          <div className="flex items-center gap-2 rounded-xl border border-slate-200 bg-white px-3.5 py-2 text-xs font-medium text-slate-600 shadow-2xs">
            <Activity className="h-3.5 w-3.5 text-teal-600" />
            {strings.home.showingForPrefix}{' '}
            <span className="font-semibold text-slate-900">
              {session?.activeUnitName ||
                session?.organizationName ||
                strings.home.allBranches}
            </span>
          </div>
        }
      />

      <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
        {data.organization && (
          <MetricCard
            label={
              session?.isPlatformAdmin
                ? strings.home.platformAdmin.orgsTitle
                : strings.nav.organization.label
            }
            value={
              session?.isPlatformAdmin
                ? data.organization.totalOrganizations
                : data.organization.totalUnits
            }
            subtext={`${data.organization.totalLocations} ${strings.organization.locationsTitle.toLowerCase()}`}
            accent="slate"
            icon={<Building2 className="h-4 w-4" />}
          />
        )}

        {data.stock && (
          <MetricCard
            label={strings.stock.colReady}
            value={data.stock.totalAvailableQty}
            subtext={`${strings.stock.colInStore}: ${data.stock.totalOnHandQty} • ${strings.stock.colSetAside}: ${data.stock.totalReservedQty}`}
            accent={data.stock.lowStockItemsCount > 0 ? 'amber' : 'teal'}
            icon={<Boxes className="h-4 w-4" />}
          />
        )}

        {data.assets && (
          <MetricCard
            label={strings.nav.assets.label}
            value={data.assets.totalAssets}
            subtext={`${data.assets.availableAssets} available • ${data.assets.checkedOutAssets} borrowed • ${data.assets.maintenanceAssets} repair`}
            accent="indigo"
            icon={<Laptop className="h-4 w-4" />}
          />
        )}

        {data.requests && (
          <MetricCard
            label={strings.nav.requests.label}
            value={data.requests.pendingApprovalCount}
            subtext={`${strings.home.manager.approvalsTitle}`}
            accent={data.requests.pendingApprovalCount > 0 ? 'amber' : 'teal'}
            icon={<ClipboardCheck className="h-4 w-4" />}
          />
        )}

        {data.loans && (
          <MetricCard
            label={
              role === 'Staff' ? strings.home.staff.borrowedTitle : strings.nav.loans.label
            }
            value={role === 'Staff' ? data.loans.myOpenLoansCount : data.loans.openLoansCount}
            subtext={`${data.loans.overdueLoansCount} late`}
            accent={data.loans.overdueLoansCount > 0 ? 'rose' : 'indigo'}
            icon={<AlertTriangle className="h-4 w-4" />}
          />
        )}

        {data.catalog && (
          <MetricCard
            label={strings.catalog.itemsTitle}
            value={data.catalog.totalItems}
            subtext={`${data.catalog.suppliersCount} ${strings.catalog.suppliersTitle.toLowerCase()}`}
            accent="teal"
            icon={<TrendingUp className="h-4 w-4" />}
          />
        )}

        {data.barcode && (
          <MetricCard
            label={strings.barcode.labelsListTitle}
            value={data.barcode.totalCodes}
            accent="slate"
            icon={<QrCode className="h-4 w-4" />}
          />
        )}

        {data.audit && (
          <MetricCard
            label={strings.nav.audit.label}
            value={data.audit.totalAuditEventsLast24h}
            accent="slate"
            icon={<ShieldAlert className="h-4 w-4" />}
          />
        )}
      </div>

      <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
        {[
          { label: 'Request items', path: '/requests', permission: 'Requests.Create' },
          { label: 'Give out or take back', path: '/loans', permission: 'Loans.ReadSelf' },
          { label: 'Stock actions', path: '/stock', permission: 'Stock.Read' },
          { label: 'Scan a label', path: '/barcode', permission: 'Barcode.Read' },
          { label: 'Add a branch', path: '/organization', permission: 'Org.Manage' },
          { label: 'Add an item', path: '/catalog', permission: 'Catalog.Manage' },
        ]
          .filter((action) => hasPermission(action.permission))
          .slice(0, 4)
          .map((action) => (
            <Link
              key={action.path}
              to={action.path}
              className="group flex items-center justify-between rounded-xl border border-slate-200 bg-white px-4 py-3 text-sm font-semibold text-slate-800 shadow-2xs transition hover:border-teal-500 hover:text-teal-700"
            >
              {action.label}
              <ArrowRight className="h-4 w-4 text-slate-400 transition group-hover:translate-x-0.5 group-hover:text-teal-600" />
            </Link>
          ))}
      </div>

      <div className="grid gap-6 lg:grid-cols-12">
        <div className="lg:col-span-12">
          <Panel
            title={strings.home.sectionAttentionTitle}
            right={
              <StatusBadge
                label={`${data.actionQueue.length}`}
                tone={data.actionQueue.some((i) => i.severity === 'critical') ? 'rose' : 'teal'}
              />
            }
          >
            {data.actionQueue.length === 0 ? (
              <p className="py-6 text-center text-sm text-slate-500">
                {strings.home.sectionAttentionEmpty}
              </p>
            ) : (
              <div className="divide-y divide-slate-100">
                {data.actionQueue.map((item) => (
                  <div
                    key={item.id}
                    className="flex items-center justify-between gap-4 py-3 first:pt-0 last:pb-0"
                  >
                    <div className="min-w-0">
                      <div className="flex items-center gap-2">
                        <StatusBadge
                          label={mapCategoryLabel(item.category)}
                          tone={statusToneFor(item.severity)}
                        />
                        <span className="truncate text-sm font-semibold text-slate-900">
                          {formatQueueTitle(item.category, item.title)}
                        </span>
                      </div>
                      <p className="mt-0.5 truncate text-xs text-slate-500">{item.subtitle}</p>
                    </div>
                    <Link
                      to={`/${item.targetModule}`}
                      className="inline-flex shrink-0 items-center gap-1 rounded-lg border border-slate-200 px-2.5 py-1.5 text-xs font-semibold text-slate-700 transition hover:border-teal-600 hover:text-teal-700"
                    >
                      {strings.common.openAction}
                      <ArrowRight className="h-3.5 w-3.5" />
                    </Link>
                  </div>
                ))}
              </div>
            )}
          </Panel>
        </div>
      </div>
    </div>
  );
}
