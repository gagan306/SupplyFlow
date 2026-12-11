import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Laptop, Pencil, Plus, Trash2, Wrench } from 'lucide-react';
import { apiRequest } from '@/shared/api/httpClient';
import { useAuth } from '@/shared/auth/AuthContext';
import {
  Button,
  ConfirmDialog,
  EmptyState,
  ErrorBanner,
  Field,
  LoadingState,
  Modal,
  ModuleHeader,
  Notice,
  Panel,
  SearchInput,
  SelectInput,
  StatusBadge,
  TextAreaInput,
  TextInput,
  statusToneFor,
} from '@/shared/ui/UiPrimitives';
import { enumLabels, formatShortDate, mapLabel, strings } from '@/content/strings';

interface AssetRow {
  id: number;
  itemId: number;
  assetTag: string;
  serialNumber: string;
  locationId: number;
  status: string;
  condition: string;
  purchaseDate: string | null;
  purchaseCost: number | null;
  warrantyUntil: string | null;
}

interface MaintenanceLogRow {
  id: number;
  maintenanceType: string;
  description: string;
  cost: number;
  performedAt: string;
  nextDueAt: string | null;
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

const emptyAssetForm = {
  itemId: '',
  assetTag: '',
  serialNumber: '',
  locationId: '',
  condition: 'New',
  status: '',
  statusReason: '',
  purchaseDate: '',
  purchaseCost: '',
  warrantyUntil: '',
};

const emptyMaintenanceForm = {
  maintenanceType: '',
  description: '',
  cost: '0',
  nextDueAt: '',
};

export default function AssetsPage() {
  const { hasPermission } = useAuth();
  const qc = useQueryClient();
  const canWrite = hasPermission('Assets.Write');

  const [search, setSearch] = useState('');
  const [statusFilter, setStatusFilter] = useState('');
  const [actionError, setActionError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [assetModalOpen, setAssetModalOpen] = useState(false);
  const [editingAsset, setEditingAsset] = useState<AssetRow | null>(null);
  const [assetForm, setAssetForm] = useState(emptyAssetForm);
  const [maintenanceAsset, setMaintenanceAsset] = useState<AssetRow | null>(null);
  const [maintenanceForm, setMaintenanceForm] = useState(emptyMaintenanceForm);
  const [deleteTarget, setDeleteTarget] = useState<AssetRow | null>(null);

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
  const maintenanceQuery = useQuery({
    queryKey: ['asset-maintenance', maintenanceAsset?.id],
    queryFn: () => apiRequest<MaintenanceLogRow[]>(`/api/v1/assets/${maintenanceAsset?.id}/maintenance`),
    enabled: maintenanceAsset !== null && hasPermission('Assets.Read'),
  });

  const onMutationError = (err: unknown) => {
    setNotice(null);
    setActionError(err instanceof Error ? err.message : strings.common.genericError);
  };

  const invalidateAssets = () => {
    void qc.invalidateQueries({ queryKey: ['assets-list'] });
    void qc.invalidateQueries({ queryKey: ['asset-maintenance'] });
    void qc.invalidateQueries({ queryKey: ['dashboard-summary'] });
  };

  const saveAsset = useMutation({
    mutationFn: () => {
      if (editingAsset) {
        return apiRequest(`/api/v1/assets/${editingAsset.id}`, {
          method: 'PUT',
          body: JSON.stringify({
            locationId: Number(assetForm.locationId),
            serialNumber: assetForm.serialNumber,
            condition: assetForm.condition,
            status: assetForm.status || null,
            statusReason: assetForm.statusReason || null,
            purchaseDate: assetForm.purchaseDate || null,
            purchaseCost: assetForm.purchaseCost ? Number(assetForm.purchaseCost) : null,
            warrantyUntil: assetForm.warrantyUntil || null,
          }),
        });
      }
      return apiRequest('/api/v1/assets', {
        method: 'POST',
        body: JSON.stringify({
          itemId: Number(assetForm.itemId),
          assetTag: assetForm.assetTag || null,
          serialNumber: assetForm.serialNumber,
          locationId: Number(assetForm.locationId),
          condition: assetForm.condition,
          purchaseDate: assetForm.purchaseDate || null,
          purchaseCost: assetForm.purchaseCost ? Number(assetForm.purchaseCost) : null,
          warrantyUntil: assetForm.warrantyUntil || null,
        }),
      });
    },
    onSuccess: () => {
      setAssetModalOpen(false);
      setEditingAsset(null);
      setAssetForm(emptyAssetForm);
      setActionError(null);
      setNotice(editingAsset ? 'Equipment updated.' : 'Equipment added.');
      invalidateAssets();
    },
    onError: onMutationError,
  });

  const addMaintenance = useMutation({
    mutationFn: () =>
      apiRequest(`/api/v1/assets/${maintenanceAsset?.id}/maintenance`, {
        method: 'POST',
        body: JSON.stringify({
          maintenanceType: maintenanceForm.maintenanceType,
          description: maintenanceForm.description,
          cost: Number(maintenanceForm.cost) || 0,
          nextDueAt: maintenanceForm.nextDueAt || null,
        }),
      }),
    onSuccess: () => {
      setMaintenanceForm(emptyMaintenanceForm);
      setActionError(null);
      setNotice('Repair log added.');
      invalidateAssets();
    },
    onError: onMutationError,
  });

  const deleteMaintenance = useMutation({
    mutationFn: (logId: number) =>
      apiRequest<void>(`/api/v1/assets/${maintenanceAsset?.id}/maintenance/${logId}`, { method: 'DELETE' }),
    onSuccess: () => {
      setActionError(null);
      invalidateAssets();
    },
    onError: onMutationError,
  });

  const deleteAsset = useMutation({
    mutationFn: (asset: AssetRow) => apiRequest<void>(`/api/v1/assets/${asset.id}`, { method: 'DELETE' }),
    onSuccess: () => {
      setDeleteTarget(null);
      setActionError(null);
      setNotice('Equipment deleted.');
      invalidateAssets();
    },
    onError: (err) => {
      setDeleteTarget(null);
      onMutationError(err);
    },
  });

  if (assetsQuery.isLoading) return <LoadingState />;
  if (assetsQuery.error) return <ErrorBanner message={strings.assets.loadError} />;

  const itemMap = new Map((itemsQuery.data ?? []).map((i) => [i.id, i]));
  const locationMap = new Map((locationsQuery.data ?? []).map((l) => [l.id, l.name]));

  const term = search.trim().toLowerCase();
  const filteredAssets = (assetsQuery.data ?? []).filter((asset) => {
    const item = itemMap.get(asset.itemId);
    const matchesTerm =
      !term ||
      asset.assetTag.toLowerCase().includes(term) ||
      asset.serialNumber.toLowerCase().includes(term) ||
      (item?.name ?? '').toLowerCase().includes(term);
    const matchesStatus = !statusFilter || asset.status === statusFilter;
    return matchesTerm && matchesStatus;
  });

  function openCreate() {
    setEditingAsset(null);
    setAssetForm({
      ...emptyAssetForm,
      itemId: String(itemsQuery.data?.[0]?.id ?? ''),
      locationId: String(locationsQuery.data?.[0]?.id ?? ''),
    });
    setAssetModalOpen(true);
  }

  function openEdit(asset: AssetRow) {
    setEditingAsset(asset);
    setAssetForm({
      itemId: String(asset.itemId),
      assetTag: asset.assetTag,
      serialNumber: asset.serialNumber,
      locationId: String(asset.locationId),
      condition: asset.condition,
      status: asset.status,
      statusReason: '',
      purchaseDate: asset.purchaseDate ?? '',
      purchaseCost: asset.purchaseCost ? String(asset.purchaseCost) : '',
      warrantyUntil: asset.warrantyUntil ?? '',
    });
    setAssetModalOpen(true);
  }

  return (
    <div className="space-y-6">
      <ModuleHeader
        eyebrow={strings.assets.eyebrow}
        title={strings.assets.title}
        description={strings.assets.description}
        actions={
          canWrite && (
            <Button icon={<Plus className="h-4 w-4" />} onClick={openCreate}>
              Add equipment
            </Button>
          )
        }
      />

      {actionError && <ErrorBanner message={actionError} />}
      {notice && (
        <Notice tone="success" onDismiss={() => setNotice(null)}>
          {notice}
        </Notice>
      )}

      <Panel
        title={strings.assets.listTitle}
        right={
          <div className="flex flex-wrap items-center gap-2">
            <div className="w-48">
              <SearchInput value={search} onChange={setSearch} placeholder="Search tag, serial, item..." />
            </div>
            <SelectInput
              value={statusFilter}
              onChange={(e) => setStatusFilter(e.target.value)}
              className="w-40"
            >
              <option value="">All statuses</option>
              {Object.entries(enumLabels.assetStatus).map(([key, label]) => (
                <option key={key} value={key}>
                  {label}
                </option>
              ))}
            </SelectInput>
          </div>
        }
      >
        {filteredAssets.length === 0 ? (
          <EmptyState
            title={strings.assets.emptyAssets}
            icon={<Laptop className="h-6 w-6" />}
            action={canWrite ? <Button size="sm" onClick={openCreate}>Add equipment</Button> : undefined}
          />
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
                  {canWrite && <th className="pb-2.5 text-right font-semibold">Actions</th>}
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-100">
                {filteredAssets.map((a) => {
                  const item = itemMap.get(a.itemId);
                  const locName = locationMap.get(a.locationId) ?? strings.common.unknownStore;
                  return (
                    <tr key={a.id} className="hover:bg-slate-50/80">
                      <td className="py-3">
                        <div className="font-mono text-sm font-bold text-teal-700">{a.assetTag}</div>
                        {item && <div className="text-sm text-slate-700">{item.name}</div>}
                      </td>
                      <td className="py-3 font-mono text-sm text-slate-700">{a.serialNumber}</td>
                      <td className="py-3 text-sm text-slate-600">{locName}</td>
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
                      <td className="py-3 text-right font-mono text-sm tabular-nums text-slate-700">
                        {a.purchaseCost ? `NPR ${a.purchaseCost.toLocaleString()}` : strings.common.noneDash}
                      </td>
                      {canWrite && (
                        <td className="py-3">
                          <div className="flex justify-end gap-1">
                            <button
                              type="button"
                              onClick={() => {
                                setMaintenanceAsset(a);
                                setMaintenanceForm(emptyMaintenanceForm);
                              }}
                              className="rounded-lg p-1.5 text-slate-500 hover:bg-sky-50 hover:text-sky-700"
                              aria-label={`Repairs for ${a.assetTag}`}
                            >
                              <Wrench className="h-3.5 w-3.5" />
                            </button>
                            <button
                              type="button"
                              onClick={() => openEdit(a)}
                              className="rounded-lg p-1.5 text-slate-500 hover:bg-teal-50 hover:text-teal-700"
                              aria-label={`Edit ${a.assetTag}`}
                            >
                              <Pencil className="h-3.5 w-3.5" />
                            </button>
                            <button
                              type="button"
                              onClick={() => setDeleteTarget(a)}
                              className="rounded-lg p-1.5 text-slate-500 hover:bg-rose-50 hover:text-rose-700"
                              aria-label={`Delete ${a.assetTag}`}
                            >
                              <Trash2 className="h-3.5 w-3.5" />
                            </button>
                          </div>
                        </td>
                      )}
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        )}
      </Panel>

      <Modal
        open={assetModalOpen}
        title={editingAsset ? `Edit ${editingAsset.assetTag}` : 'Add equipment'}
        subtitle="Equipment is tracked one by one, each with its own tag."
        onClose={() => setAssetModalOpen(false)}
        footer={
          <>
            <Button variant="secondary" onClick={() => setAssetModalOpen(false)}>
              {strings.common.cancel}
            </Button>
            <Button onClick={() => saveAsset.mutate()} loading={saveAsset.isPending}>
              {editingAsset ? strings.common.save : 'Add equipment'}
            </Button>
          </>
        }
      >
        <div className="grid gap-3 sm:grid-cols-2">
          <Field label="Catalog item" required>
            <SelectInput
              disabled={editingAsset !== null}
              value={assetForm.itemId}
              onChange={(e) => setAssetForm({ ...assetForm, itemId: e.target.value })}
            >
              <option value="">Choose an item</option>
              {(itemsQuery.data ?? []).map((item) => (
                <option key={item.id} value={item.id}>
                  {item.name} ({item.sku})
                </option>
              ))}
            </SelectInput>
          </Field>
          <Field label="Tag number" hint={editingAsset ? undefined : 'Leave empty to generate one automatically.'}>
            <TextInput
              disabled={editingAsset !== null}
              value={assetForm.assetTag}
              onChange={(e) => setAssetForm({ ...assetForm, assetTag: e.target.value })}
              placeholder="AST-0001-1234"
            />
          </Field>
          <Field label="Serial number">
            <TextInput
              value={assetForm.serialNumber}
              onChange={(e) => setAssetForm({ ...assetForm, serialNumber: e.target.value })}
            />
          </Field>
          <Field label="Store room or place" required>
            <SelectInput
              value={assetForm.locationId}
              onChange={(e) => setAssetForm({ ...assetForm, locationId: e.target.value })}
            >
              <option value="">Choose a place</option>
              {(locationsQuery.data ?? []).map((loc) => (
                <option key={loc.id} value={loc.id}>
                  {loc.name}
                </option>
              ))}
            </SelectInput>
          </Field>
          <Field label="Condition">
            <SelectInput
              value={assetForm.condition}
              onChange={(e) => setAssetForm({ ...assetForm, condition: e.target.value })}
            >
              {Object.entries(enumLabels.condition).map(([key, label]) => (
                <option key={key} value={key}>
                  {label}
                </option>
              ))}
            </SelectInput>
          </Field>
          {editingAsset && (
            <>
              <Field label="Status">
                <SelectInput
                  value={assetForm.status}
                  onChange={(e) => setAssetForm({ ...assetForm, status: e.target.value })}
                >
                  {Object.entries(enumLabels.assetStatus).map(([key, label]) => (
                    <option key={key} value={key}>
                      {label}
                    </option>
                  ))}
                </SelectInput>
              </Field>
              <div className="sm:col-span-2">
                <Field label="Reason for status change">
                  <TextInput
                    value={assetForm.statusReason}
                    onChange={(e) => setAssetForm({ ...assetForm, statusReason: e.target.value })}
                    placeholder="Example: sent for repair, found after being lost..."
                  />
                </Field>
              </div>
            </>
          )}
          <Field label="Purchase date">
            <TextInput
              type="date"
              value={assetForm.purchaseDate}
              onChange={(e) => setAssetForm({ ...assetForm, purchaseDate: e.target.value })}
            />
          </Field>
          <Field label="Purchase cost">
            <TextInput
              type="number"
              min="0"
              step="0.01"
              value={assetForm.purchaseCost}
              onChange={(e) => setAssetForm({ ...assetForm, purchaseCost: e.target.value })}
            />
          </Field>
          <Field label="Warranty until">
            <TextInput
              type="date"
              value={assetForm.warrantyUntil}
              onChange={(e) => setAssetForm({ ...assetForm, warrantyUntil: e.target.value })}
            />
          </Field>
        </div>
      </Modal>

      <Modal
        open={maintenanceAsset !== null}
        title={`Repairs for ${maintenanceAsset?.assetTag ?? ''}`}
        subtitle="Repairs and scheduled servicing for this equipment."
        onClose={() => setMaintenanceAsset(null)}
        size="lg"
      >
        <div className="space-y-4">
          <div className="rounded-xl border border-slate-200 bg-slate-50/60 p-3">
            <div className="mb-2 text-xs font-semibold uppercase tracking-wide text-slate-500">Add a repair or service</div>
            <div className="grid gap-2 sm:grid-cols-2">
              <TextInput
                placeholder="Type (e.g. Battery replacement)"
                value={maintenanceForm.maintenanceType}
                onChange={(e) => setMaintenanceForm({ ...maintenanceForm, maintenanceType: e.target.value })}
              />
              <TextInput
                type="number"
                min="0"
                step="0.01"
                placeholder="Cost"
                value={maintenanceForm.cost}
                onChange={(e) => setMaintenanceForm({ ...maintenanceForm, cost: e.target.value })}
              />
              <TextInput
                type="date"
                value={maintenanceForm.nextDueAt}
                onChange={(e) => setMaintenanceForm({ ...maintenanceForm, nextDueAt: e.target.value })}
              />
              <div className="sm:col-span-2">
                <TextAreaInput
                  rows={2}
                  placeholder="What was done?"
                  value={maintenanceForm.description}
                  onChange={(e) => setMaintenanceForm({ ...maintenanceForm, description: e.target.value })}
                />
              </div>
            </div>
            <div className="mt-2 flex justify-end">
              <Button
                size="sm"
                icon={<Plus className="h-3.5 w-3.5" />}
                onClick={() => addMaintenance.mutate()}
                loading={addMaintenance.isPending}
                disabled={!maintenanceForm.maintenanceType.trim()}
              >
                Add repair log
              </Button>
            </div>
          </div>

          {maintenanceQuery.isLoading ? (
            <LoadingState />
          ) : (maintenanceQuery.data ?? []).length === 0 ? (
            <EmptyState title="No repairs recorded yet." />
          ) : (
            <div className="divide-y divide-slate-100">
              {(maintenanceQuery.data ?? []).map((log) => (
                <div key={log.id} className="flex items-start justify-between gap-3 py-2.5 first:pt-0 last:pb-0">
                  <div>
                    <div className="flex items-center gap-2 text-sm font-semibold text-slate-900">
                      {log.maintenanceType}
                      <span className="font-mono text-xs text-slate-500">NPR {log.cost.toLocaleString()}</span>
                    </div>
                    <div className="text-xs text-slate-600">{log.description}</div>
                    <div className="text-xs text-slate-500">
                      {formatShortDate(log.performedAt)}
                      {log.nextDueAt ? ` • next due ${formatShortDate(log.nextDueAt)}` : ''}
                    </div>
                  </div>
                  <button
                    type="button"
                    onClick={() => deleteMaintenance.mutate(log.id)}
                    className="rounded-lg p-1.5 text-slate-500 hover:bg-rose-50 hover:text-rose-700"
                    aria-label="Delete repair log"
                  >
                    <Trash2 className="h-3.5 w-3.5" />
                  </button>
                </div>
              ))}
            </div>
          )}
        </div>
      </Modal>

      <ConfirmDialog
        open={deleteTarget !== null}
        title={strings.common.confirmDeleteTitle}
        message={`${strings.common.confirmDeleteMessage}${deleteTarget ? ` (${deleteTarget.assetTag})` : ''}`}
        busy={deleteAsset.isPending}
        onCancel={() => setDeleteTarget(null)}
        onConfirm={() => deleteTarget && deleteAsset.mutate(deleteTarget)}
      />
    </div>
  );
}
