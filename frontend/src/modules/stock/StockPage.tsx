import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { ArrowLeftRight, ArrowDownToLine, ArrowUpFromLine, SlidersHorizontal, Plus, Trash2 } from 'lucide-react';
import { apiRequest } from '@/shared/api/httpClient';
import { useAuth } from '@/shared/auth/AuthContext';
import {
  Button,
  EmptyState,
  ErrorBanner,
  Field,
  LoadingState,
  MetricCard,
  Modal,
  ModuleHeader,
  Notice,
  Panel,
  SelectInput,
  StatusBadge,
  Tabs,
  TextAreaInput,
  TextInput,
} from '@/shared/ui/UiPrimitives';
import { DonutChart } from '@/shared/ui/Charts';
import {
  enumLabels,
  formatQuantityWithUnit,
  formatShortDate,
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

interface GoodsReceiptRow {
  id: number;
  locationId: number;
  supplierId: number;
  receiptNumber: string;
  receivedAt: string;
}

interface CatalogItemLookup {
  id: number;
  name: string;
  sku: string;
  uomId: number;
  reorderLevel: number;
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

interface SupplierLookup {
  id: number;
  name: string;
}

interface ReceiptLineForm {
  itemId: string;
  quantity: string;
  unitCost: string;
}

type StockAction = 'receive' | 'issue' | 'adjust' | 'transfer' | null;

export default function StockPage() {
  const { hasPermission } = useAuth();
  const qc = useQueryClient();
  const canWrite = hasPermission('Stock.Write');

  const [activeTab, setActiveTab] = useState('balances');
  const [action, setAction] = useState<StockAction>(null);
  const [actionError, setActionError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);

  const [receiveForm, setReceiveForm] = useState({ locationId: '', supplierId: '', receiptNumber: '' });
  const [receiveLines, setReceiveLines] = useState<ReceiptLineForm[]>([{ itemId: '', quantity: '1', unitCost: '0' }]);
  const [issueForm, setIssueForm] = useState({ itemId: '', locationId: '', quantity: '1', note: '' });
  const [adjustForm, setAdjustForm] = useState({ itemId: '', locationId: '', quantityDelta: '0', note: '' });
  const [transferForm, setTransferForm] = useState({ itemId: '', fromLocationId: '', toLocationId: '', quantity: '1', note: '' });

  const balancesQuery = useQuery({
    queryKey: ['stock-balances'],
    queryFn: () => apiRequest<StockBalanceRow[]>('/api/v1/stock/balances'),
  });
  const movementsQuery = useQuery({
    queryKey: ['stock-movements'],
    queryFn: () => apiRequest<StockMovementRow[]>('/api/v1/stock/movements?limit=30'),
  });
  const receiptsQuery = useQuery({
    queryKey: ['stock-receipts'],
    queryFn: () => apiRequest<GoodsReceiptRow[]>('/api/v1/stock/receipts'),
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
  const suppliersQuery = useQuery({
    queryKey: ['stock-suppliers-lookup'],
    queryFn: () => apiRequest<SupplierLookup[]>('/api/v1/catalog/suppliers'),
    enabled: hasPermission('Catalog.Read'),
  });

  const onMutationError = (err: unknown) => {
    setNotice(null);
    setActionError(err instanceof Error ? err.message : strings.common.genericError);
  };

  const invalidateStock = () => {
    void qc.invalidateQueries({ queryKey: ['stock-balances'] });
    void qc.invalidateQueries({ queryKey: ['stock-movements'] });
    void qc.invalidateQueries({ queryKey: ['stock-receipts'] });
    void qc.invalidateQueries({ queryKey: ['dashboard-summary'] });
  };

  const receive = useMutation({
    mutationFn: () =>
      apiRequest('/api/v1/stock/receipts', {
        method: 'POST',
        body: JSON.stringify({
          locationId: Number(receiveForm.locationId),
          supplierId: Number(receiveForm.supplierId) || 0,
          receiptNumber: receiveForm.receiptNumber || null,
          lines: receiveLines
            .filter((line) => line.itemId)
            .map((line) => ({
              itemId: Number(line.itemId),
              quantity: Number(line.quantity) || 0,
              unitCost: Number(line.unitCost) || 0,
            })),
        }),
      }),
    onSuccess: () => {
      setAction(null);
      setReceiveLines([{ itemId: '', quantity: '1', unitCost: '0' }]);
      setActionError(null);
      setNotice('Stock received.');
      invalidateStock();
    },
    onError: onMutationError,
  });

  const issue = useMutation({
    mutationFn: () =>
      apiRequest('/api/v1/stock/issues', {
        method: 'POST',
        body: JSON.stringify({
          itemId: Number(issueForm.itemId),
          locationId: Number(issueForm.locationId),
          quantity: Number(issueForm.quantity) || 0,
          note: issueForm.note,
        }),
      }),
    onSuccess: () => {
      setAction(null);
      setActionError(null);
      setNotice('Stock issued.');
      invalidateStock();
    },
    onError: onMutationError,
  });

  const adjust = useMutation({
    mutationFn: () =>
      apiRequest('/api/v1/stock/adjustments', {
        method: 'POST',
        body: JSON.stringify({
          itemId: Number(adjustForm.itemId),
          locationId: Number(adjustForm.locationId),
          quantityDelta: Number(adjustForm.quantityDelta) || 0,
          note: adjustForm.note,
        }),
      }),
    onSuccess: () => {
      setAction(null);
      setActionError(null);
      setNotice('Stock count adjusted.');
      invalidateStock();
    },
    onError: onMutationError,
  });

  const transfer = useMutation({
    mutationFn: () =>
      apiRequest('/api/v1/stock/transfers', {
        method: 'POST',
        body: JSON.stringify({
          itemId: Number(transferForm.itemId),
          fromLocationId: Number(transferForm.fromLocationId),
          toLocationId: Number(transferForm.toLocationId),
          quantity: Number(transferForm.quantity) || 0,
          note: transferForm.note,
        }),
      }),
    onSuccess: () => {
      setAction(null);
      setActionError(null);
      setNotice('Stock transferred.');
      invalidateStock();
    },
    onError: onMutationError,
  });

  if (balancesQuery.isLoading) return <LoadingState />;
  if (balancesQuery.error) return <ErrorBanner message={strings.stock.loadError} />;

  const itemMap = new Map((itemsQuery.data ?? []).map((i) => [i.id, i]));
  const uomMap = new Map((uomsQuery.data ?? []).map((u) => [u.id, u]));
  const locationMap = new Map((locationsQuery.data ?? []).map((l) => [l.id, l.name]));
  const supplierMap = new Map((suppliersQuery.data ?? []).map((s) => [s.id, s.name]));

  function getUnitWord(itemId: number): string {
    const item = itemMap.get(itemId);
    const uom = item ? uomMap.get(item.uomId) : undefined;
    if (!uom) return 'item';
    return uom.name.split('(')[0].trim().toLowerCase();
  }

  const balanceRows = (balancesQuery.data ?? []).map((balance) => {
    const item = itemMap.get(balance.itemId);
    const reorderLevel = item?.reorderLevel ?? 0;
    const status: 'ok' | 'low' | 'out' =
      balance.availableQty <= 0 ? 'out' : balance.availableQty <= reorderLevel ? 'low' : 'ok';
    return { ...balance, item, reorderLevel, status };
  });
  const inStockCount = balanceRows.filter((row) => row.status === 'ok').length;
  const lowCount = balanceRows.filter((row) => row.status === 'low').length;
  const outCount = balanceRows.filter((row) => row.status === 'out').length;
  const totalOnHand = balanceRows.reduce((sum, row) => sum + row.onHandQty, 0);
  const totalReserved = balanceRows.reduce((sum, row) => sum + row.reservedQty, 0);
  const totalAvailable = balanceRows.reduce((sum, row) => sum + row.availableQty, 0);

  const stockStatusMeta = {
    ok: { label: 'In stock', tone: 'emerald' as const },
    low: { label: 'Running low', tone: 'amber' as const },
    out: { label: 'Out of stock', tone: 'rose' as const },
  };

  const itemOptions = (itemsQuery.data ?? []).map((item) => (
    <option key={item.id} value={item.id}>
      {item.name} ({item.sku})
    </option>
  ));
  const locationOptions = (locationsQuery.data ?? []).map((loc) => (
    <option key={loc.id} value={loc.id}>
      {loc.name}
    </option>
  ));

  return (
    <div className="space-y-6">
      <ModuleHeader
        eyebrow={strings.stock.eyebrow}
        title={strings.stock.title}
        description={strings.stock.description}
        actions={
          canWrite && (
            <>
              <Button size="sm" variant="secondary" icon={<ArrowDownToLine className="h-3.5 w-3.5" />} onClick={() => setAction('receive')}>
                Receive
              </Button>
              <Button size="sm" variant="secondary" icon={<ArrowUpFromLine className="h-3.5 w-3.5" />} onClick={() => setAction('issue')}>
                Issue
              </Button>
              <Button size="sm" variant="secondary" icon={<SlidersHorizontal className="h-3.5 w-3.5" />} onClick={() => setAction('adjust')}>
                Adjust
              </Button>
              <Button size="sm" variant="secondary" icon={<ArrowLeftRight className="h-3.5 w-3.5" />} onClick={() => setAction('transfer')}>
                Transfer
              </Button>
            </>
          )
        }
      />

      {actionError && <ErrorBanner message={actionError} />}
      {notice && (
        <Notice tone="success" onDismiss={() => setNotice(null)}>
          {notice}
        </Notice>
      )}

      <Tabs
        active={activeTab}
        onChange={setActiveTab}
        tabs={[
          { id: 'balances', label: 'Quantities', count: balancesQuery.data?.length },
          { id: 'history', label: 'History', count: movementsQuery.data?.length },
          { id: 'receipts', label: 'Deliveries', count: receiptsQuery.data?.length },
        ]}
      />

      {activeTab === 'balances' && (
        <div className="space-y-6">
          <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
            <MetricCard label="Ready to give out" value={totalAvailable} subtext="Available after set-aside stock" accent="teal" />
            <MetricCard label="In store" value={totalOnHand} subtext="Everything on the shelves" accent="slate" />
            <MetricCard label="Set aside" value={totalReserved} subtext="Reserved for requests or loans" accent="amber" />
            <MetricCard
              label="Needs attention"
              value={lowCount + outCount}
              subtext={`${lowCount} running low • ${outCount} out of stock`}
              accent={lowCount + outCount > 0 ? 'rose' : 'teal'}
            />
          </div>

          {(balancesQuery.data ?? []).length > 0 && (
            <div className="grid gap-6 lg:grid-cols-3">
              <Panel title="Stock health" subtitle="How many item groups are in each state.">
                <DonutChart
                  segments={[
                    { label: 'In stock', value: inStockCount, tone: 'emerald' },
                    { label: 'Running low', value: lowCount, tone: 'amber' },
                    { label: 'Out of stock', value: outCount, tone: 'rose' },
                  ]}
                  centerValue={balanceRows.length}
                  centerLabel="item groups"
                  caption="A group is one item in one store room. Low means at or below the item's reorder level."
                />
              </Panel>

              <div className="lg:col-span-2">
                <Panel title={strings.stock.balancesTitle} subtitle="Colours show what is ready and what is set aside.">
                  {(balancesQuery.data ?? []).length === 0 ? (
                    <EmptyState title={strings.stock.emptyBalances} />
                  ) : (
                    <div className="grid gap-3 sm:grid-cols-2">
                      {balanceRows.map((row) => {
                        const meta = stockStatusMeta[row.status];
                        const unitWord = getUnitWord(row.itemId);
                        const reservedShare =
                          row.onHandQty > 0 ? Math.min(100, (row.reservedQty / row.onHandQty) * 100) : 0;

                        return (
                          <div key={row.id} className="rounded-xl border border-slate-200 p-4">
                            <div className="flex items-start justify-between gap-2">
                              <div className="min-w-0">
                                <div className="truncate text-base font-bold text-slate-900">
                                  {row.item?.name ?? strings.common.unknownItem}
                                </div>
                                <div className="mt-0.5 truncate text-sm text-slate-500">
                                  {locationMap.get(row.locationId) ?? strings.common.unknownStore}
                                </div>
                              </div>
                              <StatusBadge label={meta.label} tone={meta.tone} />
                            </div>

                            <div className="mt-3 flex h-2.5 overflow-hidden rounded-full bg-slate-100">
                              <div className="h-full bg-teal-500" style={{ width: `${100 - reservedShare}%` }} />
                              <div className="h-full bg-amber-500" style={{ width: `${reservedShare}%` }} />
                            </div>

                            <div className="mt-3 grid grid-cols-3 gap-2 text-center">
                              <div>
                                <div className="text-lg font-bold tabular-nums text-teal-700">
                                  {formatQuantityWithUnit(row.availableQty, unitWord)}
                                </div>
                                <div className="text-xs font-medium text-slate-500">Ready</div>
                              </div>
                              <div>
                                <div className="text-lg font-bold tabular-nums text-slate-800">
                                  {formatQuantityWithUnit(row.onHandQty, unitWord)}
                                </div>
                                <div className="text-xs font-medium text-slate-500">In store</div>
                              </div>
                              <div>
                                <div className="text-lg font-bold tabular-nums text-amber-700">
                                  {formatQuantityWithUnit(row.reservedQty, unitWord)}
                                </div>
                                <div className="text-xs font-medium text-slate-500">Set aside</div>
                              </div>
                            </div>

                            {row.reorderLevel > 0 && (
                              <p className="mt-2 text-xs text-slate-500">
                                Reorder when ready stock falls below{' '}
                                {formatQuantityWithUnit(row.reorderLevel, unitWord)}.
                              </p>
                            )}
                          </div>
                        );
                      })}
                    </div>
                  )}
                </Panel>
              </div>
            </div>
          )}
        </div>
      )}

      {activeTab === 'history' && (
        <Panel title={strings.stock.historyTitle} subtitle={strings.stock.historySubtitle}>
          {(movementsQuery.data ?? []).length === 0 ? (
            <EmptyState title={strings.stock.emptyHistory} />
          ) : (
            <div className="space-y-2.5">
              {(movementsQuery.data ?? []).map((m) => {
                const item = itemMap.get(m.itemId);
                const locName = locationMap.get(m.locationId) ?? strings.common.unknownStore;
                const unitWord = getUnitWord(m.itemId);
                return (
                  <div
                    key={m.id}
                    className="flex flex-wrap items-center justify-between gap-2 rounded-lg border border-slate-200/80 p-3"
                  >
                    <div>
                      <div className="flex flex-wrap items-center gap-2">
                        <StatusBadge
                          label={mapLabel(enumLabels.movementType, m.movementType)}
                          tone={m.quantity >= 0 ? 'emerald' : 'amber'}
                        />
                        <span className="text-xs font-semibold text-slate-800">
                          {item?.name ?? item?.sku ?? strings.common.unknownItem} • {locName}
                        </span>
                      </div>
                      <p className="mt-1 text-xs text-slate-500">
                        {m.note} • {formatShortDate(m.createdAt)}
                      </p>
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
      )}

      {activeTab === 'receipts' && (
        <Panel title="Deliveries received" subtitle="Stock that arrived from suppliers.">
          {(receiptsQuery.data ?? []).length === 0 ? (
            <EmptyState title="No deliveries recorded yet." />
          ) : (
            <div className="divide-y divide-slate-100">
              {(receiptsQuery.data ?? []).map((receipt) => (
                <div key={receipt.id} className="flex flex-wrap items-center justify-between gap-2 py-2.5 first:pt-0 last:pb-0">
                  <div>
                    <div className="font-mono text-xs font-bold text-teal-700">{receipt.receiptNumber}</div>
                    <div className="text-xs text-slate-500">
                      {locationMap.get(receipt.locationId) ?? strings.common.unknownStore} •{' '}
                      {supplierMap.get(receipt.supplierId) ?? 'Supplier'}
                    </div>
                  </div>
                  <span className="text-xs text-slate-500">{formatShortDate(receipt.receivedAt)}</span>
                </div>
              ))}
            </div>
          )}
        </Panel>
      )}

      {/* Receive */}
      <Modal
        open={action === 'receive'}
        title="Receive stock"
        subtitle="Record a delivery from a supplier into a store room."
        onClose={() => setAction(null)}
        size="lg"
        footer={
          <>
            <Button variant="secondary" onClick={() => setAction(null)}>
              {strings.common.cancel}
            </Button>
            <Button
              onClick={() => receive.mutate()}
              loading={receive.isPending}
              disabled={!receiveForm.locationId || receiveLines.every((line) => !line.itemId)}
            >
              Receive stock
            </Button>
          </>
        }
      >
        <div className="grid gap-3 sm:grid-cols-3">
          <Field label="Store room" required>
            <SelectInput
              value={receiveForm.locationId}
              onChange={(e) => setReceiveForm({ ...receiveForm, locationId: e.target.value })}
            >
              <option value="">Choose a store room</option>
              {locationOptions}
            </SelectInput>
          </Field>
          <Field label="Supplier">
            <SelectInput
              value={receiveForm.supplierId}
              onChange={(e) => setReceiveForm({ ...receiveForm, supplierId: e.target.value })}
            >
              <option value="">No supplier</option>
              {(suppliersQuery.data ?? []).map((s) => (
                <option key={s.id} value={s.id}>
                  {s.name}
                </option>
              ))}
            </SelectInput>
          </Field>
          <Field label="Receipt number" hint="Leave empty to generate.">
            <TextInput
              value={receiveForm.receiptNumber}
              onChange={(e) => setReceiveForm({ ...receiveForm, receiptNumber: e.target.value })}
            />
          </Field>
        </div>

        <div className="mt-4 space-y-2">
          <div className="text-xs font-semibold uppercase tracking-wide text-slate-500">Items received</div>
          {receiveLines.map((line, index) => (
            <div key={index} className="grid gap-2 rounded-xl border border-slate-200 p-2.5 sm:grid-cols-[1fr_110px_120px_40px]">
              <SelectInput
                value={line.itemId}
                onChange={(e) => {
                  const next = [...receiveLines];
                  next[index] = { ...line, itemId: e.target.value };
                  setReceiveLines(next);
                }}
              >
                <option value="">Choose an item</option>
                {itemOptions}
              </SelectInput>
              <TextInput
                type="number"
                min="0.01"
                step="0.01"
                placeholder="Qty"
                value={line.quantity}
                onChange={(e) => {
                  const next = [...receiveLines];
                  next[index] = { ...line, quantity: e.target.value };
                  setReceiveLines(next);
                }}
              />
              <TextInput
                type="number"
                min="0"
                step="0.01"
                placeholder="Unit cost"
                value={line.unitCost}
                onChange={(e) => {
                  const next = [...receiveLines];
                  next[index] = { ...line, unitCost: e.target.value };
                  setReceiveLines(next);
                }}
              />
              <button
                type="button"
                disabled={receiveLines.length === 1}
                onClick={() => setReceiveLines(receiveLines.filter((_, i) => i !== index))}
                className="rounded-lg p-2 text-slate-400 hover:bg-rose-50 hover:text-rose-700 disabled:opacity-30"
                aria-label="Remove line"
              >
                <Trash2 className="h-3.5 w-3.5" />
              </button>
            </div>
          ))}
          <Button
            size="sm"
            variant="secondary"
            icon={<Plus className="h-3.5 w-3.5" />}
            onClick={() => setReceiveLines([...receiveLines, { itemId: '', quantity: '1', unitCost: '0' }])}
          >
            Add another item
          </Button>
        </div>
      </Modal>

      {/* Issue */}
      <Modal
        open={action === 'issue'}
        title="Issue stock"
        subtitle="Give items from a store room to a person or department."
        onClose={() => setAction(null)}
        footer={
          <>
            <Button variant="secondary" onClick={() => setAction(null)}>
              {strings.common.cancel}
            </Button>
            <Button onClick={() => issue.mutate()} loading={issue.isPending} disabled={!issueForm.itemId || !issueForm.locationId}>
              Issue stock
            </Button>
          </>
        }
      >
        <div className="grid gap-3 sm:grid-cols-2">
          <Field label="Item" required>
            <SelectInput value={issueForm.itemId} onChange={(e) => setIssueForm({ ...issueForm, itemId: e.target.value })}>
              <option value="">Choose an item</option>
              {itemOptions}
            </SelectInput>
          </Field>
          <Field label="Store room" required>
            <SelectInput value={issueForm.locationId} onChange={(e) => setIssueForm({ ...issueForm, locationId: e.target.value })}>
              <option value="">Choose a store room</option>
              {locationOptions}
            </SelectInput>
          </Field>
          <Field label="Quantity" required>
            <TextInput
              type="number"
              min="0.01"
              step="0.01"
              value={issueForm.quantity}
              onChange={(e) => setIssueForm({ ...issueForm, quantity: e.target.value })}
            />
          </Field>
          <div className="sm:col-span-2">
            <Field label="Note">
              <TextAreaInput
                rows={2}
                value={issueForm.note}
                onChange={(e) => setIssueForm({ ...issueForm, note: e.target.value })}
                placeholder="Who is it for and why?"
              />
            </Field>
          </div>
        </div>
      </Modal>

      {/* Adjust */}
      <Modal
        open={action === 'adjust'}
        title="Adjust stock count"
        subtitle="Use a positive number to add, negative to remove."
        onClose={() => setAction(null)}
        footer={
          <>
            <Button variant="secondary" onClick={() => setAction(null)}>
              {strings.common.cancel}
            </Button>
            <Button onClick={() => adjust.mutate()} loading={adjust.isPending} disabled={!adjustForm.itemId || !adjustForm.locationId}>
              Save adjustment
            </Button>
          </>
        }
      >
        <div className="grid gap-3 sm:grid-cols-2">
          <Field label="Item" required>
            <SelectInput value={adjustForm.itemId} onChange={(e) => setAdjustForm({ ...adjustForm, itemId: e.target.value })}>
              <option value="">Choose an item</option>
              {itemOptions}
            </SelectInput>
          </Field>
          <Field label="Store room" required>
            <SelectInput value={adjustForm.locationId} onChange={(e) => setAdjustForm({ ...adjustForm, locationId: e.target.value })}>
              <option value="">Choose a store room</option>
              {locationOptions}
            </SelectInput>
          </Field>
          <Field label="Change (+/-)" required>
            <TextInput
              type="number"
              step="0.01"
              value={adjustForm.quantityDelta}
              onChange={(e) => setAdjustForm({ ...adjustForm, quantityDelta: e.target.value })}
            />
          </Field>
          <div className="sm:col-span-2">
            <Field label="Note">
              <TextAreaInput
                rows={2}
                value={adjustForm.note}
                onChange={(e) => setAdjustForm({ ...adjustForm, note: e.target.value })}
                placeholder="Example: physical count found 2 boxes broken."
              />
            </Field>
          </div>
        </div>
      </Modal>

      {/* Transfer */}
      <Modal
        open={action === 'transfer'}
        title="Transfer stock"
        subtitle="Move items between two store rooms."
        onClose={() => setAction(null)}
        footer={
          <>
            <Button variant="secondary" onClick={() => setAction(null)}>
              {strings.common.cancel}
            </Button>
            <Button
              onClick={() => transfer.mutate()}
              loading={transfer.isPending}
              disabled={!transferForm.itemId || !transferForm.fromLocationId || !transferForm.toLocationId}
            >
              Transfer stock
            </Button>
          </>
        }
      >
        <div className="grid gap-3 sm:grid-cols-2">
          <div className="sm:col-span-2">
            <Field label="Item" required>
              <SelectInput value={transferForm.itemId} onChange={(e) => setTransferForm({ ...transferForm, itemId: e.target.value })}>
                <option value="">Choose an item</option>
                {itemOptions}
              </SelectInput>
            </Field>
          </div>
          <Field label="From store room" required>
            <SelectInput value={transferForm.fromLocationId} onChange={(e) => setTransferForm({ ...transferForm, fromLocationId: e.target.value })}>
              <option value="">Choose a store room</option>
              {locationOptions}
            </SelectInput>
          </Field>
          <Field label="To store room" required>
            <SelectInput value={transferForm.toLocationId} onChange={(e) => setTransferForm({ ...transferForm, toLocationId: e.target.value })}>
              <option value="">Choose a store room</option>
              {locationOptions}
            </SelectInput>
          </Field>
          <Field label="Quantity" required>
            <TextInput
              type="number"
              min="0.01"
              step="0.01"
              value={transferForm.quantity}
              onChange={(e) => setTransferForm({ ...transferForm, quantity: e.target.value })}
            />
          </Field>
          <div className="sm:col-span-2">
            <Field label="Note">
              <TextAreaInput
                rows={2}
                value={transferForm.note}
                onChange={(e) => setTransferForm({ ...transferForm, note: e.target.value })}
              />
            </Field>
          </div>
        </div>
      </Modal>
    </div>
  );
}
