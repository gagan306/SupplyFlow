import { useState, type FormEvent } from 'react';
import { useQuery } from '@tanstack/react-query';
import { QrCode, ScanLine } from 'lucide-react';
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

interface BarcodeItem {
  id: number;
  code: string;
  symbology: string;
  targetType: string;
  targetId: number;
  generatedAt: string;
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

interface AssetLookup {
  id: number;
  itemId: number;
  assetTag: string;
  status: string;
}

export default function BarcodePage() {
  const { hasPermission } = useAuth();
  const [scanInput, setScanInput] = useState('AST-SF-LAP-001');
  const [lookupResult, setLookupResult] = useState<BarcodeItem | null>(null);
  const [lookupError, setLookupError] = useState<string | null>(null);

  const codesQuery = useQuery({
    queryKey: ['barcode-codes'],
    queryFn: () => apiRequest<BarcodeItem[]>('/api/v1/barcode/codes'),
  });

  const itemsQuery = useQuery({
    queryKey: ['barcode-items-lookup'],
    queryFn: () => apiRequest<CatalogItemLookup[]>('/api/v1/catalog/items'),
    enabled: hasPermission('Catalog.Read'),
  });

  const locationsQuery = useQuery({
    queryKey: ['barcode-locations-lookup'],
    queryFn: () => apiRequest<LocationLookup[]>('/api/v1/organizations/locations'),
    enabled: hasPermission('Org.Read'),
  });

  const assetsQuery = useQuery({
    queryKey: ['barcode-assets-lookup'],
    queryFn: () => apiRequest<AssetLookup[]>('/api/v1/assets'),
    enabled: hasPermission('Assets.Read'),
  });

  async function handleLookup(e: FormEvent) {
    e.preventDefault();
    setLookupError(null);
    try {
      const res = await apiRequest<BarcodeItem>(
        `/api/v1/barcode/lookup/${encodeURIComponent(scanInput.trim())}`
      );
      setLookupResult(res);
    } catch {
      setLookupResult(null);
      setLookupError(strings.barcode.notFoundError);
    }
  }

  if (codesQuery.isLoading) return <LoadingState />;
  if (codesQuery.error) return <ErrorBanner message={strings.barcode.loadError} />;

  const itemMap = new Map((itemsQuery.data ?? []).map((i) => [i.id, i]));
  const locationMap = new Map((locationsQuery.data ?? []).map((l) => [l.id, l.name]));
  const assetMap = new Map((assetsQuery.data ?? []).map((a) => [a.id, a]));

  function resolveTargetName(targetType: string, targetId: number): string {
    if (targetType === 'Item') {
      const item = itemMap.get(targetId);
      return item?.name ?? item?.sku ?? mapLabel(enumLabels.barcodeTargetType, targetType);
    }
    if (targetType === 'Location') {
      return locationMap.get(targetId) ?? mapLabel(enumLabels.barcodeTargetType, targetType);
    }
    if (targetType === 'Asset') {
      const asset = assetMap.get(targetId);
      if (asset) {
        const item = itemMap.get(asset.itemId);
        return item ? `${item.name} (${asset.assetTag})` : asset.assetTag;
      }
      return mapLabel(enumLabels.barcodeTargetType, targetType);
    }
    return mapLabel(enumLabels.barcodeTargetType, targetType);
  }

  return (
    <div className="space-y-6">
      <ModuleHeader
        eyebrow={strings.barcode.eyebrow}
        title={strings.barcode.title}
        description={strings.barcode.description}
      />

      <div className="grid gap-6 lg:grid-cols-12">
        <div className="lg:col-span-5">
          <Panel title={strings.barcode.lookupTitle} subtitle={strings.barcode.lookupSubtitle}>
            <form onSubmit={handleLookup} className="space-y-3">
              <div className="flex gap-2">
                <input
                  value={scanInput}
                  onChange={(e) => setScanInput(e.target.value)}
                  className="w-full rounded-lg border border-slate-300 px-3 py-2 font-mono text-sm"
                  placeholder={strings.barcode.inputPlaceholder}
                />
                <button
                  type="submit"
                  className="inline-flex shrink-0 items-center gap-1.5 rounded-lg bg-teal-700 px-4 py-2 text-sm font-semibold text-white hover:bg-teal-800"
                >
                  <ScanLine className="h-4 w-4" />
                  {strings.barcode.findButton}
                </button>
              </div>
            </form>

            {lookupError && (
              <div className="mt-4">
                <ErrorBanner message={lookupError} />
              </div>
            )}

            {lookupResult && (
              <div className="mt-4 rounded-xl border border-teal-200 bg-teal-50/60 p-4">
                <div className="flex items-center justify-between">
                  <span className="font-mono text-sm font-bold text-teal-900">
                    {lookupResult.code}
                  </span>
                  <StatusBadge
                    label={mapLabel(enumLabels.symbology, lookupResult.symbology)}
                    tone="emerald"
                  />
                </div>
                <div className="mt-2 text-xs text-slate-700">
                  {strings.barcode.resultPrefix}{' '}
                  <span className="font-bold">
                    {resolveTargetName(lookupResult.targetType, lookupResult.targetId)}
                  </span>
                </div>
              </div>
            )}
          </Panel>
        </div>

        <div className="lg:col-span-7">
          <Panel title={strings.barcode.labelsListTitle}>
            {(codesQuery.data ?? []).length === 0 ? (
              <p className="py-6 text-center text-sm text-slate-500">
                {strings.barcode.emptyLabels}
              </p>
            ) : (
              <div className="divide-y divide-slate-100">
                {(codesQuery.data ?? []).map((b) => (
                  <div
                    key={b.id}
                    className="flex items-center justify-between py-2.5 first:pt-0 last:pb-0"
                  >
                    <div className="flex items-center gap-3">
                      <QrCode className="h-4 w-4 text-slate-500" />
                      <div>
                        <div className="font-mono text-sm font-semibold text-slate-900">
                          {b.code}
                        </div>
                        <div className="text-xs text-slate-500">
                          {strings.barcode.labelTypePrefix}{' '}
                          {resolveTargetName(b.targetType, b.targetId)}
                        </div>
                      </div>
                    </div>
                    <StatusBadge
                      label={mapLabel(enumLabels.symbology, b.symbology)}
                      tone={statusToneFor(b.symbology)}
                    />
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
