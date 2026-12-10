import { useQuery } from '@tanstack/react-query';
import { apiRequest } from '@/shared/api/httpClient';
import { useAuth } from '@/shared/auth/AuthContext';
import {
  ErrorBanner,
  LoadingState,
  ModuleHeader,
  Panel,
  StatusBadge,
  statusToneFor,
} from '@/shared/ui/UiPrimitives';
import { enumLabels, mapLabel, strings } from '@/content/strings';

interface AssetRow {
  id: number;
  itemId: number;
  assetTag: string;
  serialNumber: string;
  locationId: number;
  status: string;
  condition: string;
  purchaseCost: number | null;
  warrantyUntil: string | null;
}

interface CatalogItemLookup {
  id: number;
  name: string;
  sku: string;
}

interface LocationLookup {
  id: number;
  name: string;
}

export default function AssetsPage() {
  const { hasPermission } = useAuth();
  const assetsQuery = useQuery({
    queryKey: ['assets-list'],
    queryFn: () => apiRequest<AssetRow[]>('/api/v1/assets'),
  });
  const itemsQuery = useQuery({
    queryKey: ['assets-items-lookup'],
    queryFn: () => apiRequest<CatalogItemLookup[]>('/api/v1/catalog/items'),
    enabled: hasPermission('Catalog.Read'),
  });
  const locationsQuery = useQuery({
    queryKey: ['assets-locations-lookup'],
    queryFn: () => apiRequest<LocationLookup[]>('/api/v1/organizations/locations'),
    enabled: hasPermission('Org.Read'),
  });

  if (assetsQuery.isLoading) return <LoadingState />;
  if (assetsQuery.error) return <ErrorBanner message={strings.assets.loadError} />;

  const itemMap = new Map((itemsQuery.data ?? []).map((i) => [i.id, i]));
  const locationMap = new Map((locationsQuery.data ?? []).map((l) => [l.id, l.name]));

  return (
    <div className="space-y-6">
      <ModuleHeader
        eyebrow={strings.assets.eyebrow}
        title={strings.assets.title}
        description={strings.assets.description}
      />

      <Panel title={strings.assets.listTitle}>
        {(assetsQuery.data ?? []).length === 0 ? (
          <p className="py-6 text-center text-sm text-slate-500">{strings.assets.emptyAssets}</p>
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full text-left text-sm">
              <thead>
                <tr className="border-b border-slate-200 text-xs text-slate-500">
                  <th className="pb-2.5 font-semibold">{strings.assets.colTag}</th>
                  <th className="pb-2.5 font-semibold">{strings.assets.colSerial}</th>
                  <th className="pb-2.5 font-semibold">{strings.assets.colPlace}</th>
                  <th className="pb-2.5 font-semibold">{strings.assets.colStatus}</th>
                  <th className="pb-2.5 font-semibold">{strings.assets.colCondition}</th>
                  <th className="pb-2.5 text-right font-semibold">{strings.assets.colCost}</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-100">
                {(assetsQuery.data ?? []).map((a) => {
                  const item = itemMap.get(a.itemId);
                  const locName = locationMap.get(a.locationId) ?? strings.common.unknownStore;
                  return (
                    <tr key={a.id} className="hover:bg-slate-50/80">
                      <td className="py-3">
                        <div className="font-mono text-xs font-bold text-teal-700">
                          {a.assetTag}
                        </div>
                        {item && <div className="text-xs text-slate-700">{item.name}</div>}
                      </td>
                      <td className="py-3 font-mono text-xs text-slate-700">{a.serialNumber}</td>
                      <td className="py-3 text-xs text-slate-600">{locName}</td>
                      <td className="py-3">
                        <StatusBadge
                          label={mapLabel(enumLabels.assetStatus, a.status)}
                          tone={statusToneFor(a.status)}
                        />
                      </td>
                      <td className="py-3">
                        <StatusBadge
                          label={mapLabel(enumLabels.condition, a.condition)}
                          tone={statusToneFor(a.condition)}
                        />
                      </td>
                      <td className="py-3 text-right font-mono text-xs tabular-nums text-slate-700">
                        {a.purchaseCost
                          ? `NPR ${a.purchaseCost.toLocaleString()}`
                          : strings.common.noneDash}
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
  );
}
