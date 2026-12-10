import { useState, type FormEvent } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Check, ArrowUpRight, Send, X } from 'lucide-react';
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

interface SupplyRequestRow {
  id: number;
  requestNumber: string;
  requestingUnitId: number;
  supplyingUnitId: number;
  requestedBy: number;
  priority: string;
  status: string;
  reason: string;
  createdAt: string;
}

interface OrgUnitLookup {
  id: number;
  name: string;
}

interface CatalogItemLookup {
  id: number;
  name: string;
  sku: string;
}

export default function RequestsPage() {
  const { hasPermission, session } = useAuth();
  const qc = useQueryClient();
  const [selectedItemId, setSelectedItemId] = useState<string>('');
  const [reason, setReason] = useState('');
  const [priority, setPriority] = useState('Normal');
  const [qty, setQty] = useState('10');
  const [actionError, setActionError] = useState<string | null>(null);
  const [confirmMessage, setConfirmMessage] = useState<string | null>(null);

  const requestsQuery = useQuery({
    queryKey: ['supply-requests'],
    queryFn: () => apiRequest<SupplyRequestRow[]>('/api/v1/requests'),
  });
  const unitsQuery = useQuery({
    queryKey: ['requests-units-lookup'],
    queryFn: () => apiRequest<OrgUnitLookup[]>('/api/v1/organizations/units'),
    enabled: hasPermission('Org.Read'),
  });
  const itemsQuery = useQuery({
    queryKey: ['requests-items-lookup'],
    queryFn: () => apiRequest<CatalogItemLookup[]>('/api/v1/catalog/items'),
    enabled: hasPermission('Catalog.Read'),
  });

  const activeItemId = selectedItemId
    ? Number(selectedItemId)
    : itemsQuery.data?.[0]?.id ?? 1;

  const createReq = useMutation({
    mutationFn: () =>
      apiRequest('/api/v1/requests', {
        method: 'POST',
        body: JSON.stringify({
          priority,
          reason,
          lines: [{ itemId: activeItemId, requestedQty: Number(qty) || 1, note: reason }],
        }),
      }),
    onSuccess: () => {
      setReason('');
      setActionError(null);
      setConfirmMessage(strings.requests.confirmSent);
      void qc.invalidateQueries({ queryKey: ['supply-requests'] });
      void qc.invalidateQueries({ queryKey: ['dashboard-summary'] });
    },
    onError: () => {
      setConfirmMessage(null);
      setActionError(strings.requests.actionErrorFallback);
    },
  });

  const decideReq = useMutation({
    mutationFn: ({ id, decision }: { id: number; decision: string }) =>
      apiRequest(`/api/v1/requests/${id}/decision`, {
        method: 'POST',
        body: JSON.stringify({ decision, comment: `${decision} from workspace` }),
      }),
    onSuccess: () => {
      setActionError(null);
      void qc.invalidateQueries({ queryKey: ['supply-requests'] });
      void qc.invalidateQueries({ queryKey: ['dashboard-summary'] });
    },
    onError: (err) => {
      if (err instanceof Error && err.message.toLowerCase().includes('own')) {
        setActionError(strings.requests.ownApprovalError);
      } else {
        setActionError(strings.requests.actionErrorFallback);
      }
    },
  });

  function handleSubmit(e: FormEvent) {
    e.preventDefault();
    createReq.mutate();
  }

  if (requestsQuery.isLoading) return <LoadingState />;
  if (requestsQuery.error) return <ErrorBanner message={strings.requests.loadError} />;

  const unitMap = new Map((unitsQuery.data ?? []).map((u) => [u.id, u.name]));

  return (
    <div className="space-y-6">
      <ModuleHeader
        eyebrow={strings.requests.eyebrow}
        title={strings.requests.title}
        description={strings.requests.description}
      />

      {actionError && <ErrorBanner message={actionError} />}
      {confirmMessage && (
        <div className="rounded-xl border border-emerald-200 bg-emerald-50 px-4 py-3 text-sm font-medium text-emerald-900">
          {confirmMessage}
        </div>
      )}

      <div className="grid gap-6 lg:grid-cols-12">
        <div className="lg:col-span-8">
          <Panel title={strings.requests.listTitle}>
            {(requestsQuery.data ?? []).length === 0 ? (
              <p className="py-6 text-center text-sm text-slate-500">
                {strings.requests.emptyRequests}
              </p>
            ) : (
              <div className="space-y-3">
                {(requestsQuery.data ?? []).map((r) => {
                  const canDecide =
                    hasPermission('Requests.Approve') &&
                    r.status === 'Submitted' &&
                    r.requestedBy !== session?.userId;

                  const fromBranch =
                    unitMap.get(r.requestingUnitId) ?? strings.common.unknownBranch;
                  const toBranch =
                    unitMap.get(r.supplyingUnitId) ?? strings.common.unknownBranch;

                  return (
                    <div
                      key={r.id}
                      className="rounded-xl border border-slate-200 p-4 transition hover:border-slate-300"
                    >
                      <div className="flex flex-wrap items-center justify-between gap-2">
                        <div className="flex items-center gap-2.5">
                          <span className="font-mono text-sm font-bold text-slate-900">
                            {r.requestNumber}
                          </span>
                          <StatusBadge
                            label={mapLabel(enumLabels.requestStatus, r.status)}
                            tone={statusToneFor(r.status)}
                          />
                          <StatusBadge
                            label={mapLabel(enumLabels.priority, r.priority)}
                            tone={statusToneFor(r.priority)}
                          />
                        </div>
                        <span className="text-xs text-slate-600">
                          {fromBranch} {strings.requests.fromToConnector} {toBranch}
                        </span>
                      </div>

                      <p className="mt-2 text-sm text-slate-700">{r.reason}</p>

                      {canDecide && (
                        <div className="mt-3 flex flex-wrap gap-2 border-t border-slate-100 pt-3">
                          <button
                            type="button"
                            onClick={() => decideReq.mutate({ id: r.id, decision: 'Approved' })}
                            className="inline-flex items-center gap-1 rounded-lg bg-emerald-700 px-3 py-1.5 text-xs font-semibold text-white hover:bg-emerald-800"
                          >
                            <Check className="h-3.5 w-3.5" />
                            {strings.requests.approveButton}
                          </button>
                          <button
                            type="button"
                            onClick={() => decideReq.mutate({ id: r.id, decision: 'Escalated' })}
                            className="inline-flex items-center gap-1 rounded-lg bg-amber-600 px-3 py-1.5 text-xs font-semibold text-white hover:bg-amber-700"
                          >
                            <ArrowUpRight className="h-3.5 w-3.5" />
                            {strings.requests.escalateButton}
                          </button>
                          <button
                            type="button"
                            onClick={() => decideReq.mutate({ id: r.id, decision: 'Rejected' })}
                            className="inline-flex items-center gap-1 rounded-lg border border-rose-300 bg-rose-50 px-3 py-1.5 text-xs font-semibold text-rose-700 hover:bg-rose-100"
                          >
                            <X className="h-3.5 w-3.5" />
                            {strings.requests.rejectButton}
                          </button>
                        </div>
                      )}
                    </div>
                  );
                })}
              </div>
            )}
          </Panel>
        </div>

        <div className="lg:col-span-4">
          {hasPermission('Requests.Create') && (
            <Panel
              title={strings.requests.newRequestTitle}
              subtitle={strings.requests.newRequestSubtitle}
            >
              <form onSubmit={handleSubmit} className="space-y-3">
                {(itemsQuery.data ?? []).length > 0 && (
                  <div>
                    <label className="text-xs font-semibold text-slate-600">
                      {strings.requests.itemLabel}
                    </label>
                    <select
                      value={selectedItemId || String(activeItemId)}
                      onChange={(e) => setSelectedItemId(e.target.value)}
                      className="mt-1 w-full rounded-lg border border-slate-300 px-3 py-2 text-sm"
                    >
                      {(itemsQuery.data ?? []).map((item) => (
                        <option key={item.id} value={item.id}>
                          {item.name} ({item.sku})
                        </option>
                      ))}
                    </select>
                  </div>
                )}
                <div>
                  <label className="text-xs font-semibold text-slate-600">
                    {strings.requests.priorityLabel}
                  </label>
                  <select
                    value={priority}
                    onChange={(e) => setPriority(e.target.value)}
                    className="mt-1 w-full rounded-lg border border-slate-300 px-3 py-2 text-sm"
                  >
                    <option value="Low">{enumLabels.priority.Low}</option>
                    <option value="Normal">{enumLabels.priority.Normal}</option>
                    <option value="High">{enumLabels.priority.High}</option>
                    <option value="Urgent">{enumLabels.priority.Urgent}</option>
                  </select>
                </div>
                <div>
                  <label className="text-xs font-semibold text-slate-600">
                    {strings.requests.qtyLabel}
                  </label>
                  <input
                    type="number"
                    min="1"
                    required
                    value={qty}
                    onChange={(e) => setQty(e.target.value)}
                    className="mt-1 w-full rounded-lg border border-slate-300 px-3 py-2 font-mono text-sm"
                  />
                </div>
                <div>
                  <label className="text-xs font-semibold text-slate-600">
                    {strings.requests.reasonLabel}
                  </label>
                  <textarea
                    required
                    rows={3}
                    value={reason}
                    onChange={(e) => setReason(e.target.value)}
                    className="mt-1 w-full rounded-lg border border-slate-300 px-3 py-2 text-sm"
                    placeholder={strings.requests.reasonPlaceholder}
                  />
                </div>
                <button
                  type="submit"
                  disabled={createReq.isPending}
                  className="inline-flex w-full items-center justify-center gap-1.5 rounded-lg bg-slate-900 px-4 py-2 text-sm font-semibold text-white hover:bg-teal-700 disabled:opacity-50"
                >
                  <Send className="h-4 w-4" />
                  {createReq.isPending
                    ? strings.requests.sendingButton
                    : strings.requests.sendButton}
                </button>
              </form>
            </Panel>
          )}
        </div>
      </div>
    </div>
  );
}
