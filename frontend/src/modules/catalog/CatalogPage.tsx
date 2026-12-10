import { useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { apiRequest } from '@/shared/api/httpClient';
import {
  ErrorBanner,
  LoadingState,
  ModuleHeader,
  Panel,
  StatusBadge,
  statusToneFor,
} from '@/shared/ui/UiPrimitives';
import { enumLabels, mapLabel, strings } from '@/content/strings';

interface CatalogItem {
  id: number;
  name: string;
  sku: string;
  description: string;
  itemKind: string;
  reorderLevel: number;
  isActive: boolean;
}

interface SupplierItem {
  id: number;
  name: string;
  contactName: string;
  phone: string;
  email: string;
  address: string;
}

export default function CatalogPage() {
  const [kindFilter, setKindFilter] = useState<'ALL' | 'Consumable' | 'Reusable'>('ALL');
  const itemsQuery = useQuery({
    queryKey: ['catalog-items', kindFilter],
    queryFn: () =>
      apiRequest<CatalogItem[]>(
        kindFilter === 'ALL' ? '/api/v1/catalog/items' : `/api/v1/catalog/items?kind=${kindFilter}`
      ),
  });
  const suppliersQuery = useQuery({
    queryKey: ['catalog-suppliers'],
    queryFn: () => apiRequest<SupplierItem[]>('/api/v1/catalog/suppliers'),
  });

  if (itemsQuery.isLoading) return <LoadingState />;
  if (itemsQuery.error) return <ErrorBanner message={strings.catalog.loadError} />;

  const filterLabels: Record<'ALL' | 'Consumable' | 'Reusable', string> = {
    ALL: strings.catalog.filterAll,
    Consumable: strings.catalog.filterConsumable,
    Reusable: strings.catalog.filterReusable,
  };

  return (
    <div className="space-y-6">
      <ModuleHeader
        eyebrow={strings.catalog.eyebrow}
        title={strings.catalog.title}
        description={strings.catalog.description}
        actions={
          <div className="inline-flex rounded-lg border border-slate-200 bg-white p-1">
            {(['ALL', 'Consumable', 'Reusable'] as const).map((k) => (
              <button
                key={k}
                type="button"
                onClick={() => setKindFilter(k)}
                className={`rounded-md px-3 py-1 text-xs font-semibold transition ${
                  kindFilter === k
                    ? 'bg-slate-900 text-white'
                    : 'text-slate-600 hover:text-slate-900'
                }`}
              >
                {filterLabels[k]}
              </button>
            ))}
          </div>
        }
      />

      <div className="grid gap-6 lg:grid-cols-12">
        <div className="lg:col-span-8">
          <Panel title={strings.catalog.itemsTitle}>
            {(itemsQuery.data ?? []).length === 0 ? (
              <p className="py-6 text-center text-sm text-slate-500">{strings.catalog.emptyItems}</p>
            ) : (
              <div className="overflow-x-auto">
                <table className="w-full text-left text-sm">
                  <thead>
                    <tr className="border-b border-slate-200 text-xs text-slate-500">
                      <th className="pb-2.5 font-semibold">{strings.catalog.colCode}</th>
                      <th className="pb-2.5 font-semibold">{strings.catalog.colName}</th>
                      <th className="pb-2.5 font-semibold">{strings.catalog.colType}</th>
                      <th className="pb-2.5 text-right font-semibold">
                        {strings.catalog.colWarnBelow}
                      </th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-slate-100">
                    {(itemsQuery.data ?? []).map((item) => (
                      <tr key={item.id} className="hover:bg-slate-50/80">
                        <td className="py-3 font-mono text-xs font-semibold text-teal-700">
                          {item.sku}
                        </td>
                        <td className="py-3">
                          <div className="font-semibold text-slate-900">{item.name}</div>
                          <div className="text-xs text-slate-500">{item.description}</div>
                        </td>
                        <td className="py-3">
                          <StatusBadge
                            label={mapLabel(enumLabels.itemKind, item.itemKind)}
                            tone={statusToneFor(item.itemKind)}
                          />
                        </td>
                        <td className="py-3 text-right font-mono text-xs tabular-nums text-slate-700">
                          {item.reorderLevel}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}
          </Panel>
        </div>

        <div className="lg:col-span-4">
          <Panel title={strings.catalog.suppliersTitle} subtitle={strings.catalog.suppliersSubtitle}>
            {(suppliersQuery.data ?? []).length === 0 ? (
              <p className="py-6 text-center text-sm text-slate-500">
                {strings.catalog.emptySuppliers}
              </p>
            ) : (
              <div className="space-y-3">
                {(suppliersQuery.data ?? []).map((s) => (
                  <div key={s.id} className="rounded-xl border border-slate-200 p-3">
                    <div className="text-sm font-bold text-slate-900">{s.name}</div>
                    <div className="mt-1 text-xs text-slate-600">
                      {s.contactName} • {s.phone}
                    </div>
                    <div className="text-xs text-slate-500">{s.email}</div>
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
