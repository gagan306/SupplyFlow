import { useState, type FormEvent } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { ArrowUpRight, Check, ChevronDown, ChevronUp, PackageCheck, Plus, Send, Truck, X } from 'lucide-react';
import { apiRequest } from '@/shared/api/httpClient';
import { useAuth } from '@/shared/auth/AuthContext';
import {
  Button,
  EmptyState,
  ErrorBanner,
  Field,
  LoadingState,
  Modal,
  ModuleHeader,
  Notice,
  Panel,
  SelectInput,
  StatusBadge,
  TextAreaInput,
  TextInput,
  statusToneFor,
} from '@/shared/ui/UiPrimitives';
import { enumLabels, formatShortDate, mapLabel, strings } from '@/content/strings';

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

interface SupplyRequestLineRow {
  id: number;
  itemId: number;
  requestedQty: number;
  approvedQty: number;
  dispatchedQty: number;
  receivedQty: number;
  note: string;
}

interface ApprovalRow {
  id: number;
  approverId: number;
  decision: string;
  comment: string;
  decidedAt: string;
}

interface ShipmentRow {
  shipment: { id: number; status: string; fromLocationId: number; toLocationId: number; dispatchedAt: string | null };
  lines: { id: number; itemId: number; quantity: number }[];
}

interface RequestDetail {
  request: SupplyRequestRow;
  lines: SupplyRequestLineRow[];
  approvals: ApprovalRow[];
  shipments: ShipmentRow[];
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

interface LocationLookup {
  id: number;
  name: string;
}

interface RequestLineForm {
  itemId: string;
  qty: string;
  note: string;
}

export default function RequestsPage() {
  const { hasPermission, session } = useAuth();
  const qc = useQueryClient();

  const [statusFilter, setStatusFilter] = useState('');
  const [expandedId, setExpandedId] = useState<number | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);
  const [confirmMessage, setConfirmMessage] = useState<string | null>(null);

  const [priority, setPriority] = useState('Normal');
  const [reason, setReason] = useState('');
  const [createLines, setCreateLines] = useState<RequestLineForm[]>([{ itemId: '', qty: '10', note: '' }]);

  const [decisionTarget, setDecisionTarget] = useState<{ request: SupplyRequestRow; decision: string } | null>(null);
  const [decisionComment, setDecisionComment] = useState('');
  const [dispatchTarget, setDispatchTarget] = useState<SupplyRequestRow | null>(null);
  const [dispatchForm, setDispatchForm] = useState({ fromLocationId: '', toLocationId: '', note: '' });
  const [receiveTarget, setReceiveTarget] = useState<SupplyRequestRow | null>(null);
  const [receiveShipmentId, setReceiveShipmentId] = useState('');

  const requestsQuery = useQuery({
    queryKey: ['supply-requests', statusFilter],
    queryFn: () =>
      apiRequest<SupplyRequestRow[]>(
        statusFilter ? `/api/v1/requests?status=${statusFilter}` : '/api/v1/requests'
      ),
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
  const locationsQuery = useQuery({
    queryKey: ['requests-locations-lookup'],
    queryFn: () => apiRequest<LocationLookup[]>('/api/v1/organizations/locations'),
    enabled: hasPermission('Org.Read'),
  });
  const detailQuery = useQuery({
    queryKey: ['supply-request-detail', expandedId],
    queryFn: () => apiRequest<RequestDetail>(`/api/v1/requests/${expandedId}`),
    enabled: expandedId !== null,
  });

  const onMutationError = (err: unknown) => {
    const message = err instanceof Error ? err.message : strings.requests.actionErrorFallback;
    setConfirmMessage(null);
    setActionError(message.toLowerCase().includes('own') ? strings.requests.ownApprovalError : message);
  };

  const invalidateRequests = () => {
    void qc.invalidateQueries({ queryKey: ['supply-requests'] });
    void qc.invalidateQueries({ queryKey: ['supply-request-detail'] });
    void qc.invalidateQueries({ queryKey: ['dashboard-summary'] });
    void qc.invalidateQueries({ queryKey: ['stock-balances'] });
    void qc.invalidateQueries({ queryKey: ['stock-movements'] });
  };

  const createReq = useMutation({
    mutationFn: () =>
      apiRequest('/api/v1/requests', {
        method: 'POST',
        body: JSON.stringify({
          priority,
          reason,
          lines: createLines
            .filter((line) => line.itemId)
            .map((line) => ({
              itemId: Number(line.itemId),
              requestedQty: Number(line.qty) || 1,
              note: line.note || reason,
            })),
        }),
      }),
    onSuccess: () => {
      setReason('');
      setCreateLines([{ itemId: '', qty: '10', note: '' }]);
      setActionError(null);
      setConfirmMessage(strings.requests.confirmSent);
      invalidateRequests();
    },
    onError: onMutationError,
  });

  const decideReq = useMutation({
    mutationFn: () =>
      apiRequest(`/api/v1/requests/${decisionTarget?.request.id}/decision`, {
        method: 'POST',
        body: JSON.stringify({
          decision: decisionTarget?.decision,
          comment: decisionComment || `${decisionTarget?.decision} from workspace`,
        }),
      }),
    onSuccess: () => {
      setDecisionTarget(null);
      setDecisionComment('');
      setActionError(null);
      invalidateRequests();
    },
    onError: onMutationError,
  });

  const cancelReq = useMutation({
    mutationFn: (request: SupplyRequestRow) =>
      apiRequest(`/api/v1/requests/${request.id}/cancel`, { method: 'POST' }),
    onSuccess: () => {
      setActionError(null);
      invalidateRequests();
    },
    onError: onMutationError,
  });

  const dispatchReq = useMutation({
    mutationFn: () =>
      apiRequest(`/api/v1/requests/${dispatchTarget?.id}/dispatch`, {
        method: 'POST',
        body: JSON.stringify({
          fromLocationId: Number(dispatchForm.fromLocationId),
          toLocationId: Number(dispatchForm.toLocationId),
          note: dispatchForm.note,
        }),
      }),
    onSuccess: () => {
      setDispatchTarget(null);
      setActionError(null);
      setConfirmMessage('Shipment dispatched.');
      invalidateRequests();
    },
    onError: onMutationError,
  });

  const receiveReq = useMutation({
    mutationFn: () =>
      apiRequest(`/api/v1/requests/${receiveTarget?.id}/receive`, {
        method: 'POST',
        body: JSON.stringify({ shipmentId: Number(receiveShipmentId) }),
      }),
    onSuccess: () => {
      setReceiveTarget(null);
      setReceiveShipmentId('');
      setActionError(null);
      setConfirmMessage('Delivery received and stock updated.');
      invalidateRequests();
    },
    onError: onMutationError,
  });

  function handleSubmit(e: FormEvent) {
    e.preventDefault();
    createReq.mutate();
  }

  if (requestsQuery.isLoading) return <LoadingState />;
  if (requestsQuery.error) return <ErrorBanner message={strings.requests.loadError} />;

  const unitMap = new Map((unitsQuery.data ?? []).map((u) => [u.id, u.name]));
  const itemMap = new Map((itemsQuery.data ?? []).map((i) => [i.id, i]));
  const locationMap = new Map((locationsQuery.data ?? []).map((l) => [l.id, l.name]));

  return (
    <div className="space-y-6">
      <ModuleHeader
        eyebrow={strings.requests.eyebrow}
        title={strings.requests.title}
        description={strings.requests.description}
      />

      {actionError && <ErrorBanner message={actionError} />}
      {confirmMessage && (
        <Notice tone="success" onDismiss={() => setConfirmMessage(null)}>
          {confirmMessage}
        </Notice>
      )}

      <div className="grid gap-6 lg:grid-cols-12">
        <div className="lg:col-span-8">
          <Panel
            title={strings.requests.listTitle}
            right={
              <SelectInput value={statusFilter} onChange={(e) => setStatusFilter(e.target.value)} className="w-44">
                <option value="">All statuses</option>
                {Object.entries(enumLabels.requestStatus).map(([key, label]) => (
                  <option key={key} value={key}>
                    {label}
                  </option>
                ))}
              </SelectInput>
            }
          >
            {(requestsQuery.data ?? []).length === 0 ? (
              <EmptyState title={strings.requests.emptyRequests} />
            ) : (
              <div className="space-y-3">
                {(requestsQuery.data ?? []).map((r) => {
                  const canDecide =
                    hasPermission('Requests.Approve') &&
                    (r.status === 'Submitted' || r.status === 'Escalated') &&
                    r.requestedBy !== session?.userId;
                  const canCancel =
                    r.requestedBy === session?.userId && (r.status === 'Submitted' || r.status === 'Draft');
                  const canDispatch =
                    hasPermission('Requests.Dispatch') &&
                    (r.status === 'Approved' || r.status === 'PartiallyApproved');
                  const canReceive = hasPermission('Requests.Dispatch') && r.status === 'Dispatched';
                  const isExpanded = expandedId === r.id;

                  const fromBranch = unitMap.get(r.requestingUnitId) ?? strings.common.unknownBranch;
                  const toBranch = unitMap.get(r.supplyingUnitId) ?? strings.common.unknownBranch;

                  return (
                    <div
                      key={r.id}
                      className="rounded-xl border border-slate-200 p-4 transition hover:border-slate-300"
                    >
                      <div className="flex flex-wrap items-center justify-between gap-2">
                        <div className="flex flex-wrap items-center gap-2.5">
                          <span className="font-mono text-sm font-bold text-slate-900">{r.requestNumber}</span>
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
                      <div className="mt-1 text-xs text-slate-400">{formatShortDate(r.createdAt)}</div>

                      <div className="mt-3 flex flex-wrap items-center gap-2 border-t border-slate-100 pt-3">
                        {canDecide && (
                          <>
                            <Button
                              size="sm"
                              variant="success"
                              icon={<Check className="h-3.5 w-3.5" />}
                              onClick={() => {
                                setDecisionComment('');
                                setDecisionTarget({ request: r, decision: 'Approved' });
                              }}
                            >
                              {strings.requests.approveButton}
                            </Button>
                            <Button
                              size="sm"
                              variant="secondary"
                              icon={<ArrowUpRight className="h-3.5 w-3.5" />}
                              onClick={() => {
                                setDecisionComment('');
                                setDecisionTarget({ request: r, decision: 'Escalated' });
                              }}
                            >
                              {strings.requests.escalateButton}
                            </Button>
                            <Button
                              size="sm"
                              variant="danger"
                              icon={<X className="h-3.5 w-3.5" />}
                              onClick={() => {
                                setDecisionComment('');
                                setDecisionTarget({ request: r, decision: 'Rejected' });
                              }}
                            >
                              {strings.requests.rejectButton}
                            </Button>
                          </>
                        )}
                        {canDispatch && (
                          <Button
                            size="sm"
                            variant="secondary"
                            icon={<Truck className="h-3.5 w-3.5" />}
                            onClick={() => {
                              setDispatchForm({
                                fromLocationId: String(locationsQuery.data?.[0]?.id ?? ''),
                                toLocationId: String(locationsQuery.data?.[1]?.id ?? ''),
                                note: '',
                              });
                              setDispatchTarget(r);
                            }}
                          >
                            Dispatch
                          </Button>
                        )}
                        {canReceive && (
                          <Button
                            size="sm"
                            variant="secondary"
                            icon={<PackageCheck className="h-3.5 w-3.5" />}
                            onClick={() => {
                              setExpandedId(r.id);
                              setReceiveShipmentId('');
                              setReceiveTarget(r);
                            }}
                          >
                            Confirm delivery
                          </Button>
                        )}
                        {canCancel && (
                          <Button size="sm" variant="ghost" onClick={() => cancelReq.mutate(r)}>
                            Cancel request
                          </Button>
                        )}
                        <Button
                          size="sm"
                          variant="ghost"
                          icon={isExpanded ? <ChevronUp className="h-3.5 w-3.5" /> : <ChevronDown className="h-3.5 w-3.5" />}
                          onClick={() => setExpandedId(isExpanded ? null : r.id)}
                        >
                          {isExpanded ? 'Hide details' : 'View details'}
                        </Button>
                      </div>

                      {isExpanded && (
                        <div className="mt-3 rounded-xl border border-slate-200 bg-slate-50/60 p-3">
                          {detailQuery.isLoading ? (
                            <LoadingState />
                          ) : detailQuery.data ? (
                            <div className="space-y-3">
                              <div>
                                <div className="mb-1 text-xs font-bold uppercase tracking-wide text-slate-500">
                                  Requested items
                                </div>
                                <div className="divide-y divide-slate-200">
                                  {detailQuery.data.lines.map((line) => (
                                    <div key={line.id} className="flex flex-wrap items-center justify-between gap-2 py-1.5 text-xs">
                                      <span className="font-semibold text-slate-800">
                                        {itemMap.get(line.itemId)?.name ?? strings.common.unknownItem}
                                      </span>
                                      <span className="font-mono text-slate-600">
                                        asked {line.requestedQty} • approved {line.approvedQty} • sent {line.dispatchedQty} • received {line.receivedQty}
                                      </span>
                                    </div>
                                  ))}
                                </div>
                              </div>
                              {detailQuery.data.approvals.length > 0 && (
                                <div>
                                  <div className="mb-1 text-xs font-bold uppercase tracking-wide text-slate-500">
                                    Decisions
                                  </div>
                                  {detailQuery.data.approvals.map((approval) => (
                                    <div key={approval.id} className="py-1 text-xs text-slate-600">
                                      <span className="font-semibold">{mapLabel(enumLabels.requestStatus, approval.decision, approval.decision)}</span>
                                      {' • '}
                                      {approval.comment || 'No comment'}
                                      {' • '}
                                      {formatShortDate(approval.decidedAt)}
                                    </div>
                                  ))}
                                </div>
                              )}
                              {detailQuery.data.shipments.length > 0 && (
                                <div>
                                  <div className="mb-1 text-xs font-bold uppercase tracking-wide text-slate-500">
                                    Shipments
                                  </div>
                                  {detailQuery.data.shipments.map((shipment) => (
                                    <div key={shipment.shipment.id} className="flex flex-wrap items-center justify-between gap-2 py-1 text-xs text-slate-600">
                                      <span>
                                        #{shipment.shipment.id} • {locationMap.get(shipment.shipment.fromLocationId) ?? 'Store'} →{' '}
                                        {locationMap.get(shipment.shipment.toLocationId) ?? 'Store'}
                                      </span>
                                      <StatusBadge label={shipment.shipment.status} tone={statusToneFor(shipment.shipment.status)} />
                                    </div>
                                  ))}
                                </div>
                              )}
                            </div>
                          ) : (
                            <ErrorBanner message="Could not load request details." />
                          )}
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
            <Panel title={strings.requests.newRequestTitle} subtitle={strings.requests.newRequestSubtitle}>
              <form onSubmit={handleSubmit} className="space-y-3">
                <div>
                  <label className="text-xs font-semibold text-slate-600">{strings.requests.priorityLabel}</label>
                  <SelectInput value={priority} onChange={(e) => setPriority(e.target.value)} className="mt-1">
                    <option value="Low">{enumLabels.priority.Low}</option>
                    <option value="Normal">{enumLabels.priority.Normal}</option>
                    <option value="High">{enumLabels.priority.High}</option>
                    <option value="Urgent">{enumLabels.priority.Urgent}</option>
                  </SelectInput>
                </div>

                <div className="space-y-2">
                  <label className="text-xs font-semibold text-slate-600">Items needed</label>
                  {createLines.map((line, index) => (
                    <div key={index} className="space-y-1.5 rounded-lg border border-slate-200 p-2">
                      <SelectInput
                        value={line.itemId}
                        onChange={(e) => {
                          const next = [...createLines];
                          next[index] = { ...line, itemId: e.target.value };
                          setCreateLines(next);
                        }}
                      >
                        <option value="">Choose an item</option>
                        {(itemsQuery.data ?? []).map((item) => (
                          <option key={item.id} value={item.id}>
                            {item.name} ({item.sku})
                          </option>
                        ))}
                      </SelectInput>
                      <div className="flex gap-1.5">
                        <TextInput
                          type="number"
                          min="1"
                          value={line.qty}
                          onChange={(e) => {
                            const next = [...createLines];
                            next[index] = { ...line, qty: e.target.value };
                            setCreateLines(next);
                          }}
                          className="w-24"
                          placeholder="Qty"
                        />
                        <TextInput
                          value={line.note}
                          onChange={(e) => {
                            const next = [...createLines];
                            next[index] = { ...line, note: e.target.value };
                            setCreateLines(next);
                          }}
                          placeholder="Note (optional)"
                        />
                        <Button
                          type="button"
                          size="sm"
                          variant="ghost"
                          disabled={createLines.length === 1}
                          onClick={() => setCreateLines(createLines.filter((_, i) => i !== index))}
                        >
                          <X className="h-3.5 w-3.5" />
                        </Button>
                      </div>
                    </div>
                  ))}
                  <Button
                    type="button"
                    size="sm"
                    variant="secondary"
                    icon={<Plus className="h-3.5 w-3.5" />}
                    onClick={() => setCreateLines([...createLines, { itemId: '', qty: '1', note: '' }])}
                  >
                    Add another item
                  </Button>
                </div>

                <div>
                  <label className="text-xs font-semibold text-slate-600">{strings.requests.reasonLabel}</label>
                  <TextAreaInput
                    required
                    rows={3}
                    value={reason}
                    onChange={(e) => setReason(e.target.value)}
                    className="mt-1"
                    placeholder={strings.requests.reasonPlaceholder}
                  />
                </div>

                <Button
                  type="submit"
                  className="w-full"
                  icon={<Send className="h-4 w-4" />}
                  loading={createReq.isPending}
                  disabled={!reason.trim() || createLines.every((line) => !line.itemId)}
                >
                  {createReq.isPending ? strings.requests.sendingButton : strings.requests.sendButton}
                </Button>
              </form>
            </Panel>
          )}
        </div>
      </div>

      <Modal
        open={decisionTarget !== null}
        title={`${decisionTarget?.decision ?? ''} ${decisionTarget?.request.requestNumber ?? ''}`}
        subtitle={decisionTarget?.request.reason}
        onClose={() => setDecisionTarget(null)}
        footer={
          <>
            <Button variant="secondary" onClick={() => setDecisionTarget(null)}>
              Cancel
            </Button>
            <Button
              variant={decisionTarget?.decision === 'Rejected' ? 'danger' : decisionTarget?.decision === 'Escalated' ? 'secondary' : 'success'}
              onClick={() => decideReq.mutate()}
              loading={decideReq.isPending}
            >
              Confirm {decisionTarget?.decision?.toLowerCase()}
            </Button>
          </>
        }
      >
        <Field label="Comment" hint="The requesting branch will see this comment.">
          <TextAreaInput
            rows={3}
            value={decisionComment}
            onChange={(e) => setDecisionComment(e.target.value)}
            placeholder="Example: Approved 20 reams, the rest next month."
          />
        </Field>
      </Modal>

      <Modal
        open={dispatchTarget !== null}
        title={`Dispatch ${dispatchTarget?.requestNumber ?? ''}`}
        subtitle="Stock leaves the source store room and the branch confirms delivery."
        onClose={() => setDispatchTarget(null)}
        footer={
          <>
            <Button variant="secondary" onClick={() => setDispatchTarget(null)}>
              Cancel
            </Button>
            <Button
              onClick={() => dispatchReq.mutate()}
              loading={dispatchReq.isPending}
              disabled={!dispatchForm.fromLocationId || !dispatchForm.toLocationId}
            >
              Dispatch shipment
            </Button>
          </>
        }
      >
        <div className="grid gap-3 sm:grid-cols-2">
          <Field label="From store room" required>
            <SelectInput
              value={dispatchForm.fromLocationId}
              onChange={(e) => setDispatchForm({ ...dispatchForm, fromLocationId: e.target.value })}
            >
              <option value="">Choose source</option>
              {(locationsQuery.data ?? []).map((loc) => (
                <option key={loc.id} value={loc.id}>
                  {loc.name}
                </option>
              ))}
            </SelectInput>
          </Field>
          <Field label="To store room" required>
            <SelectInput
              value={dispatchForm.toLocationId}
              onChange={(e) => setDispatchForm({ ...dispatchForm, toLocationId: e.target.value })}
            >
              <option value="">Choose destination</option>
              {(locationsQuery.data ?? []).map((loc) => (
                <option key={loc.id} value={loc.id}>
                  {loc.name}
                </option>
              ))}
            </SelectInput>
          </Field>
          <div className="sm:col-span-2">
            <Field label="Note">
              <TextInput
                value={dispatchForm.note}
                onChange={(e) => setDispatchForm({ ...dispatchForm, note: e.target.value })}
              />
            </Field>
          </div>
        </div>
      </Modal>

      <Modal
        open={receiveTarget !== null}
        title={`Confirm delivery for ${receiveTarget?.requestNumber ?? ''}`}
        onClose={() => setReceiveTarget(null)}
        footer={
          <>
            <Button variant="secondary" onClick={() => setReceiveTarget(null)}>
              Cancel
            </Button>
            <Button
              variant="success"
              onClick={() => receiveReq.mutate()}
              loading={receiveReq.isPending}
              disabled={!receiveShipmentId}
            >
              Confirm received
            </Button>
          </>
        }
      >
        <Field label="Shipment" required>
          <SelectInput value={receiveShipmentId} onChange={(e) => setReceiveShipmentId(e.target.value)}>
            <option value="">Choose the shipment that arrived</option>
            {(detailQuery.data?.shipments ?? [])
              .filter((shipment) => shipment.shipment.status !== 'Received')
              .map((shipment) => (
                <option key={shipment.shipment.id} value={shipment.shipment.id}>
                  #{shipment.shipment.id} • {locationMap.get(shipment.shipment.fromLocationId) ?? 'Store'} →{' '}
                  {locationMap.get(shipment.shipment.toLocationId) ?? 'Store'}
                </option>
              ))}
          </SelectInput>
        </Field>
        <p className="mt-3 rounded-lg bg-slate-50 px-3 py-2 text-xs text-slate-600">
          Confirming adds the delivered quantities to the destination store room.
        </p>
      </Modal>
    </div>
  );
}
