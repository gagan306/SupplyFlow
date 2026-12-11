import { useState, type FormEvent } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Download, FileDown, IdCard, Plus, QrCode, ScanLine, Tag, Trash2 } from 'lucide-react';
import { apiDownload, apiRequest } from '@/shared/api/httpClient';
import { useAuth } from '@/shared/auth/AuthContext';
import {
  Button,
  ConfirmDialog,
  EmptyState,
  ErrorBanner,
  Field,
  LoadingState,
  ModuleHeader,
  Notice,
  Panel,
  SelectInput,
  StatusBadge,
  TextInput,
} from '@/shared/ui/UiPrimitives';
import { enumLabels, formatShortDate, mapLabel, strings } from '@/content/strings';

interface BarcodeItem {
  id: number;
  code: string;
  symbology: string;
  targetType: string;
  targetId: number;
  isActive: boolean;
  generatedAt: string;
  printedAt: string | null;
}

interface LabelBatchRow {
  id: number;
  count: number;
  fileUrl: string;
  createdAt: string;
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

interface UserLookup {
  id: number;
  fullName: string;
}

export default function BarcodePage() {
  const { hasPermission } = useAuth();
  const qc = useQueryClient();
  const canGenerate = hasPermission('Barcode.Generate');

  const [scanInput, setScanInput] = useState('AST-SF-LAP-001');
  const [lookupResult, setLookupResult] = useState<BarcodeItem | null>(null);
  const [lookupError, setLookupError] = useState<string | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [deleteTarget, setDeleteTarget] = useState<BarcodeItem | null>(null);
  const [generateForm, setGenerateForm] = useState({
    symbology: 'QR',
    targetType: 'Item',
    targetId: '',
    customCode: '',
  });
  const [batchForm, setBatchForm] = useState({ count: '10', fileUrl: '' });

  const codesQuery = useQuery({
    queryKey: ['barcode-codes'],
    queryFn: () => apiRequest<BarcodeItem[]>('/api/v1/barcode/codes'),
  });
  const labelsQuery = useQuery({
    queryKey: ['barcode-label-batches'],
    queryFn: () => apiRequest<LabelBatchRow[]>('/api/v1/barcode/labels'),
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
  const usersQuery = useQuery({
    queryKey: ['barcode-users-lookup'],
    queryFn: () => apiRequest<UserLookup[]>('/api/v1/users/directory'),
  });

  const onMutationError = (err: unknown) => {
    setNotice(null);
    setActionError(err instanceof Error ? err.message : strings.common.genericError);
  };

  const invalidate = () => {
    void qc.invalidateQueries({ queryKey: ['barcode-codes'] });
    void qc.invalidateQueries({ queryKey: ['barcode-label-batches'] });
    void qc.invalidateQueries({ queryKey: ['dashboard-summary'] });
  };

  const generate = useMutation({
    mutationFn: () =>
      apiRequest<BarcodeItem>('/api/v1/barcode/codes', {
        method: 'POST',
        body: JSON.stringify({
          symbology: generateForm.symbology,
          targetType: generateForm.targetType,
          targetId: Number(generateForm.targetId),
          customCode: generateForm.customCode || null,
        }),
      }),
    onSuccess: () => {
      setActionError(null);
      setNotice('Label created.');
      setGenerateForm({ ...generateForm, customCode: '' });
      invalidate();
    },
    onError: onMutationError,
  });

  const toggleActive = useMutation({
    mutationFn: (record: BarcodeItem) =>
      apiRequest(`/api/v1/barcode/codes/${record.id}`, {
        method: 'PUT',
        body: JSON.stringify({ isActive: !record.isActive, markPrinted: false }),
      }),
    onSuccess: () => {
      setActionError(null);
      invalidate();
    },
    onError: onMutationError,
  });

  const markPrinted = useMutation({
    mutationFn: (record: BarcodeItem) =>
      apiRequest(`/api/v1/barcode/codes/${record.id}`, {
        method: 'PUT',
        body: JSON.stringify({ isActive: record.isActive, markPrinted: true }),
      }),
    onSuccess: () => {
      setActionError(null);
      invalidate();
    },
    onError: onMutationError,
  });

  const deleteCode = useMutation({
    mutationFn: (record: BarcodeItem) =>
      apiRequest<void>(`/api/v1/barcode/codes/${record.id}`, { method: 'DELETE' }),
    onSuccess: () => {
      setDeleteTarget(null);
      setActionError(null);
      setNotice('Label deleted.');
      invalidate();
    },
    onError: (err) => {
      setDeleteTarget(null);
      onMutationError(err);
    },
  });

  const createBatch = useMutation({
    mutationFn: () =>
      apiRequest('/api/v1/barcode/labels', {
        method: 'POST',
        body: JSON.stringify({ count: Number(batchForm.count), fileUrl: batchForm.fileUrl }),
      }),
    onSuccess: () => {
      setActionError(null);
      setNotice('Label batch saved.');
      setBatchForm({ count: '10', fileUrl: '' });
      invalidate();
    },
    onError: onMutationError,
  });

  const deleteBatch = useMutation({
    mutationFn: (batch: LabelBatchRow) =>
      apiRequest<void>(`/api/v1/barcode/labels/${batch.id}`, { method: 'DELETE' }),
    onSuccess: () => {
      setActionError(null);
      invalidate();
    },
    onError: onMutationError,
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

  async function downloadFile(path: string, filename: string) {
    setActionError(null);
    try {
      await apiDownload(path, filename);
    } catch (err) {
      setActionError(err instanceof Error ? err.message : strings.common.genericError);
    }
  }

  if (codesQuery.isLoading) return <LoadingState />;
  if (codesQuery.error) return <ErrorBanner message={strings.barcode.loadError} />;

  const itemMap = new Map((itemsQuery.data ?? []).map((i) => [i.id, i]));
  const locationMap = new Map((locationsQuery.data ?? []).map((l) => [l.id, l.name]));
  const assetMap = new Map((assetsQuery.data ?? []).map((a) => [a.id, a]));
  const userMap = new Map((usersQuery.data ?? []).map((u) => [u.id, u.fullName]));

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
    if (targetType === 'User') {
      return userMap.get(targetId) ?? mapLabel(enumLabels.barcodeTargetType, targetType);
    }
    return mapLabel(enumLabels.barcodeTargetType, targetType);
  }

  const targetOptions: { id: number; label: string }[] =
    generateForm.targetType === 'Item'
      ? (itemsQuery.data ?? []).map((i) => ({ id: i.id, label: `${i.name} (${i.sku})` }))
      : generateForm.targetType === 'Asset'
        ? (assetsQuery.data ?? []).map((a) => ({ id: a.id, label: `${a.assetTag} (${a.status})` }))
        : generateForm.targetType === 'Location'
          ? (locationsQuery.data ?? []).map((l) => ({ id: l.id, label: l.name }))
          : (usersQuery.data ?? []).map((u) => ({ id: u.id, label: u.fullName }));

  return (
    <div className="space-y-6">
      <ModuleHeader
        eyebrow={strings.barcode.eyebrow}
        title={strings.barcode.title}
        description={strings.barcode.description}
      />

      {actionError && <ErrorBanner message={actionError} />}
      {notice && (
        <Notice tone="success" onDismiss={() => setNotice(null)}>
          {notice}
        </Notice>
      )}

      <div className="grid gap-6 lg:grid-cols-12">
        <div className="space-y-6 lg:col-span-5">
          <Panel title={strings.barcode.lookupTitle} subtitle={strings.barcode.lookupSubtitle}>
            <form onSubmit={handleLookup} className="space-y-3">
              <div className="flex gap-2">
                <TextInput
                  value={scanInput}
                  onChange={(e) => setScanInput(e.target.value)}
                  className="font-mono"
                  placeholder={strings.barcode.inputPlaceholder}
                />
                <Button type="submit" icon={<ScanLine className="h-4 w-4" />}>
                  {strings.barcode.findButton}
                </Button>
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
                  <span className="font-mono text-sm font-bold text-teal-900">{lookupResult.code}</span>
                  <StatusBadge label={mapLabel(enumLabels.symbology, lookupResult.symbology)} tone="emerald" />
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

          {canGenerate && (
            <Panel title="Create a label" subtitle="Give an item, place, person, or equipment a scannable code.">
              <div className="grid gap-3 sm:grid-cols-2">
                <Field label="What is it for">
                  <SelectInput
                    value={generateForm.targetType}
                    onChange={(e) => setGenerateForm({ ...generateForm, targetType: e.target.value, targetId: '' })}
                  >
                    {Object.entries(enumLabels.barcodeTargetType).map(([key, label]) => (
                      <option key={key} value={key}>
                        {label}
                      </option>
                    ))}
                  </SelectInput>
                </Field>
                <Field label="Which record" required>
                  <SelectInput
                    value={generateForm.targetId}
                    onChange={(e) => setGenerateForm({ ...generateForm, targetId: e.target.value })}
                  >
                    <option value="">Choose one</option>
                    {targetOptions.map((option) => (
                      <option key={option.id} value={option.id}>
                        {option.label}
                      </option>
                    ))}
                  </SelectInput>
                </Field>
                <Field label="Code type">
                  <SelectInput
                    value={generateForm.symbology}
                    onChange={(e) => setGenerateForm({ ...generateForm, symbology: e.target.value })}
                  >
                    <option value="QR">{enumLabels.symbology.QR}</option>
                    <option value="Code128">{enumLabels.symbology.Code128}</option>
                  </SelectInput>
                </Field>
                <Field label="Custom code" hint="Optional.">
                  <TextInput
                    value={generateForm.customCode}
                    onChange={(e) => setGenerateForm({ ...generateForm, customCode: e.target.value })}
                    placeholder="Auto-generated"
                  />
                </Field>
              </div>
              <div className="mt-3 flex justify-end">
                <Button
                  size="sm"
                  icon={<QrCode className="h-3.5 w-3.5" />}
                  onClick={() => generate.mutate()}
                  loading={generate.isPending}
                  disabled={!generateForm.targetId}
                >
                  Create label
                </Button>
              </div>
            </Panel>
          )}

          {canGenerate && (
            <Panel title="Label batches" subtitle="Record sheets of labels that were printed.">
              <div className="grid gap-2 sm:grid-cols-2">
                <TextInput
                  type="number"
                  min="1"
                  value={batchForm.count}
                  onChange={(e) => setBatchForm({ ...batchForm, count: e.target.value })}
                  placeholder="How many labels"
                />
                <TextInput
                  value={batchForm.fileUrl}
                  onChange={(e) => setBatchForm({ ...batchForm, fileUrl: e.target.value })}
                  placeholder="File link (optional)"
                />
              </div>
              <div className="mt-2 flex justify-end">
                <Button
                  size="sm"
                  variant="secondary"
                  icon={<Plus className="h-3.5 w-3.5" />}
                  onClick={() => createBatch.mutate()}
                  loading={createBatch.isPending}
                >
                  Save batch
                </Button>
              </div>
              <div className="mt-3 divide-y divide-slate-100">
                {(labelsQuery.data ?? []).map((batch) => (
                  <div key={batch.id} className="flex items-center justify-between py-2 text-xs">
                    <span className="font-semibold text-slate-800">
                      {batch.count} labels • {formatShortDate(batch.createdAt)}
                    </span>
                    <button
                      type="button"
                      onClick={() => deleteBatch.mutate(batch)}
                      className="rounded-lg p-1.5 text-slate-400 hover:bg-rose-50 hover:text-rose-700"
                      aria-label="Delete label batch"
                    >
                      <Trash2 className="h-3.5 w-3.5" />
                    </button>
                  </div>
                ))}
                {(labelsQuery.data ?? []).length === 0 && (
                  <p className="py-3 text-center text-xs text-slate-500">No batches saved yet.</p>
                )}
              </div>
            </Panel>
          )}
        </div>

        <div className="lg:col-span-7">
          <Panel title={strings.barcode.labelsListTitle}>
            {(codesQuery.data ?? []).length === 0 ? (
              <EmptyState title={strings.barcode.emptyLabels} icon={<Tag className="h-6 w-6" />} />
            ) : (
              <div className="divide-y divide-slate-100">
                {(codesQuery.data ?? []).map((b) => (
                  <div
                    key={b.id}
                    className={`flex flex-wrap items-center justify-between gap-2 py-3 first:pt-0 last:pb-0 ${b.isActive ? '' : 'opacity-60'}`}
                  >
                    <div className="flex items-center gap-3">
                      <QrCode className="h-4 w-4 text-slate-500" />
                      <div>
                        <div className="font-mono text-sm font-semibold text-slate-900">{b.code}</div>
                        <div className="text-xs text-slate-500">
                          {strings.barcode.labelTypePrefix}{' '}
                          {resolveTargetName(b.targetType, b.targetId)}
                        </div>
                      </div>
                    </div>
                    <div className="flex items-center gap-1.5">
                      <StatusBadge
                        label={mapLabel(enumLabels.symbology, b.symbology)}
                        tone={b.isActive ? 'emerald' : 'slate'}
                      />
                      <Button
                        size="sm"
                        variant="ghost"
                        icon={<FileDown className="h-3.5 w-3.5" />}
                        onClick={() => void downloadFile(`/api/v1/barcode/labels/pdf?ids=${b.id}`, `label-${b.code}.pdf`)}
                      >
                        Label PDF
                      </Button>
                      <Button
                        size="sm"
                        variant="ghost"
                        icon={<Download className="h-3.5 w-3.5" />}
                        onClick={() => void downloadFile(`/api/v1/barcode/codes/${b.id}/image?format=svg`, `${b.code}.svg`)}
                      >
                        Image
                      </Button>
                      {b.targetType === 'User' && (
                        <Button
                          size="sm"
                          variant="ghost"
                          icon={<IdCard className="h-3.5 w-3.5" />}
                          onClick={() => void downloadFile(`/api/v1/barcode/users/${b.targetId}/card.pdf`, `staff-card-${b.targetId}.pdf`)}
                        >
                          ID card
                        </Button>
                      )}
                      {canGenerate && (
                        <>
                          <Button size="sm" variant="ghost" onClick={() => markPrinted.mutate(b)}>
                            {b.printedAt ? 'Printed' : 'Mark printed'}
                          </Button>
                          <Button size="sm" variant="ghost" onClick={() => toggleActive.mutate(b)}>
                            {b.isActive ? 'Pause' : 'Activate'}
                          </Button>
                          <button
                            type="button"
                            onClick={() => setDeleteTarget(b)}
                            className="rounded-lg p-1.5 text-slate-400 hover:bg-rose-50 hover:text-rose-700"
                            aria-label={`Delete ${b.code}`}
                          >
                            <Trash2 className="h-3.5 w-3.5" />
                          </button>
                        </>
                      )}
                    </div>
                  </div>
                ))}
              </div>
            )}
          </Panel>
        </div>
      </div>

      <ConfirmDialog
        open={deleteTarget !== null}
        title={strings.common.confirmDeleteTitle}
        message={`${strings.common.confirmDeleteMessage}${deleteTarget ? ` (${deleteTarget.code})` : ''}`}
        busy={deleteCode.isPending}
        onCancel={() => setDeleteTarget(null)}
        onConfirm={() => deleteTarget && deleteCode.mutate(deleteTarget)}
      />
    </div>
  );
}
