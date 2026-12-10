import { useQuery } from '@tanstack/react-query';
import { apiRequest } from '@/shared/api/httpClient';
import { useAuth } from '@/shared/auth/AuthContext';
import {
  ErrorBanner,
  LoadingState,
  ModuleHeader,
  Panel,
  StatusBadge,
} from '@/shared/ui/UiPrimitives';
import {
  enumLabels,
  formatQuantityWithUnit,
  mapLabel,
  strings,
} from '@/content/strings';

interface StockBalanceRow {
  id: number;
  itemId: number;
  locationId: number;
  onHandQty: number;
  reservedQty: number;
  availableQty: number;
}

interface StockMovementRow {
  id: number;
  itemId: number;
  locationId: number;
  movementType: string;
  quantity: number;
  referenceType: string;
  note: string;
  createdAt: string;
}

interface CatalogItemLookup {
  id: number;
  name: string;
  sku: string;
  uomId: number;
}

interface UomLookup {
  id: number;
  name: string;
  symbol: string;
}

interface LocationLookup {
  id: number;
  name: string;
}

export default function StockPage() {
  const { hasPermission } = useAuth();
  const balancesQuery = useQuery({
    queryKey: ['stock-balances'],
    queryFn: () => apiRequest<StockBalanceRow[]>('/api/v1/stock/balances'),
  });
  const movementsQuery = useQuery({
    queryKey: ['stock-movements'],
    queryFn: () => apiRequest<StockMovementRow[]>('/api/v1/stock/movements?limit=30'),
  });
  const itemsQuery = useQuery({
    queryKey: ['stock-items-lookup'],
    queryFn: () => apiRequest<CatalogItemLookup[]>('/api/v1/catalog/items'),
    enabled: hasPermission('Catalog.Read'),
  });
  const uomsQuery = useQuery({
    queryKey: ['stock-uoms-lookup'],
    queryFn: () => apiRequest<UomLookup[]>('/api/v1/catalog/uoms'),
    enabled: hasPermission('Catalog.Read'),
  });
  const locationsQuery = useQuery({
    queryKey: ['stock-locations-lookup'],
    queryFn: () => apiRequest<LocationLookup[]>('/api/v1/organizations/locations'),
    enabled: hasPermission('Org.Read'),
  });

  if (balancesQuery.isLoading) return <LoadingState />;
  if (balancesQuery.error) return <ErrorBanner message={strings.stock.loadError} />;

  const itemMap = new Map((itemsQuery.data ?? []).map((i) => [i.id, i]));
  const uomMap = new Map((uomsQuery.data ?? []).map((u) => [u.id, u]));
  const locationMap = new Map((locationsQuery.data ?? []).map((l) => [l.id, l.name]));

  function getUnitWord(itemId: number): string {
    const item = itemMap.get(itemId);
    const uom = item ? uomMap.get(item.uomId) : undefined;
    if (!uom) return 'item';
    return uom.name.split('(')[0].trim().toLowerCase();
  }

  return (
    <div className="space-y-6">
      <ModuleHeader
        eyebrow={strings.stock.eyebrow}
        title={strings.stock.title}
        description={strings.stock.description}
      />

      <div className="grid gap-6 lg:grid-cols-12">
        <div className="lg:col-span-6">
          <Panel title={strings.stock.balancesTitle}>
            {(balancesQuery.data ?? []).length === 0 ? (
              <p className="py-6 text-center text-sm text-slate-500">
                {strings.stock.emptyBalances}
              </p>
            ) : (
              <div className="overflow-x-auto">
                <table className="w-full text-left text-sm">
                  <thead>
                    <tr className="border-b border-slate-200 text-xs text-slate-500">
                      <th className="pb-2 font-semibold">{strings.stock.colItemAndPlace}</th>
                      <th className="pb-2 text-right font-semibold">{strings.stock.colInStore}</th>
                      <th className="pb-2 text-right font-semibold">{strings.stock.colSetAside}</th>
                      <th className="pb-2 text-right font-semibold">{strings.stock.colReady}</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-slate-100">
                    {(balancesQuery.data ?? []).map((b) => {
                      const item = itemMap.get(b.itemId);
                      const locName = locationMap.get(b.locationId) ?? strings.common.unknownStore;
                      const unitWord = getUnitWord(b.itemId);
                      return (
                        <tr key={b.id}>
                          <td className="py-2.5 text-xs text-slate-700">
                            <div className="font-semibold text-slate-900">
                              {item?.name ?? item?.sku ?? strings.common.unknownItem}
                            </div>
                            <div className="text-slate-500">{locName}</div>
                          </td>
                          <td className="py-2.5 text-right font-mono tabular-nums text-slate-700">
                            {formatQuantityWithUnit(b.onHandQty, unitWord)}
                          </td>
                          <td className="py-2.5 text-right font-mono tabular-nums text-amber-700">
                            {formatQuantityWithUnit(b.reservedQty, unitWord)}
                          </td>
                          <td className="py-2.5 text-right font-mono font-bold tabular-nums text-teal-700">
                            {formatQuantityWithUnit(b.availableQty, unitWord)}
                          </td>
                        </tr>
                      );
                    })}
                  </tbody>
                </table>
              </div>
            )}
          </Panel>
        </div>

        <div className="lg:col-span-6">
          <Panel title={strings.stock.historyTitle} subtitle={strings.stock.historySubtitle}>
            {(movementsQuery.data ?? []).length === 0 ? (
              <p className="py-6 text-center text-sm text-slate-500">
                {strings.stock.emptyHistory}
              </p>
            ) : (
              <div className="space-y-2.5">
                {(movementsQuery.data ?? []).map((m) => {
                  const item = itemMap.get(m.itemId);
                  const locName = locationMap.get(m.locationId) ?? strings.common.unknownStore;
                  const unitWord = getUnitWord(m.itemId);
                  return (
                    <div
                      key={m.id}
                      className="flex items-center justify-between rounded-lg border border-slate-200/80 p-3"
                    >
                      <div>
                        <div className="flex items-center gap-2">
                          <StatusBadge
                            label={mapLabel(enumLabels.movementType, m.movementType)}
                            tone={m.quantity >= 0 ? 'emerald' : 'amber'}
                          />
                          <span className="text-xs font-semibold text-slate-800">
                            {item?.name ?? item?.sku ?? strings.common.unknownItem} • {locName}
                          </span>
                        </div>
                        <p className="mt-1 text-xs text-slate-500">{m.note}</p>
                      </div>
                      <span
                        className={`font-mono text-sm font-bold tabular-nums ${
                          m.quantity >= 0 ? 'text-emerald-700' : 'text-rose-700'
                        }`}
                      >
                        {m.quantity > 0 ? '+' : ''}
                        {formatQuantityWithUnit(m.quantity, unitWord)}
                      </span>
                    </div>
                  );
                })}
              </div>
            )}
          </Panel>
        </div>
      </div>
    </div>
  );
}
