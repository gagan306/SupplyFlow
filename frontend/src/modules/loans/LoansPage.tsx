import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { CalendarClock, CheckCircle2, HandCoins, Plus, Undo2, XCircle } from 'lucide-react';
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
  Tabs,
  TextAreaInput,
  TextInput,
  statusToneFor,
} from '@/shared/ui/UiPrimitives';
import {
  enumLabels,
  formatDaysLate,
  formatDueDate,
  formatShortDate,
  mapLabel,
  strings,
} from '@/content/strings';

interface LoanRow {
  id: number;
  assetId: number;
  borrowerUserId: number;
  issuedBy: number;
  issuedAt: string;
  dueAt: string;
  returnedAt: string | null;
  conditionOut: string;
  conditionIn: string | null;
  status: string;
  note: string;
}

interface ReservationRow {
  id: number;
  assetId: number;
  userId: number;
  fromDate: string;
  toDate: string;
  status: string;
}

interface AssetLookup {
  id: number;
  itemId: number;
  assetTag: string;
  status: string;
  locationId: number;
}

interface ItemLookup {
  id: number;
  name: string;
  sku: string;
}

interface UserLookup {
  id: number;
  fullName: string;
  email: string;
}

function defaultDueAt(): string {
  const date = new Date();
  date.setDate(date.getDate() + 7);
  date.setMinutes(date.getMinutes() - date.getTimezoneOffset());
  return date.toISOString().slice(0, 16);
}

function defaultFromDate(): string {
  const date = new Date();
  date.setMinutes(date.getMinutes() - date.getTimezoneOffset());
  return date.toISOString().slice(0, 16);
}

function defaultToDate(): string {
  const date = new Date();
  date.setDate(date.getDate() + 3);
  date.setMinutes(date.getMinutes() - date.getTimezoneOffset());
  return date.toISOString().slice(0, 16);
}

export default function LoansPage() {
  const { hasPermission, session } = useAuth();
  const qc = useQueryClient();
  const canIssue = hasPermission('Loans.Checkout');

  const [activeTab, setActiveTab] = useState('loans');
  const [search, setSearch] = useState('');
  const [actionError, setActionError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);

  const [checkoutOpen, setCheckoutOpen] = useState(false);
  const [checkoutForm, setCheckoutForm] = useState({
    assetId: '',
    borrowerUserId: '',
    dueAt: defaultDueAt(),
    conditionOut: 'Good',
    note: '',
  });

  const [returningLoan, setReturningLoan] = useState<LoanRow | null>(null);
  const [returnForm, setReturnForm] = useState({ conditionIn: 'Good', note: '' });

  const [reservationOpen, setReservationOpen] = useState(false);
  const [reservationForm, setReservationForm] = useState({
    assetId: '',
    fromDate: defaultFromDate(),
    toDate: defaultToDate(),
  });

  const loansQuery = useQuery({
    queryKey: ['loans-list'],
    queryFn: () => apiRequest<LoanRow[]>('/api/v1/loans'),
  });
  const reservationsQuery = useQuery({
    queryKey: ['reservations-list'],
    queryFn: () => apiRequest<ReservationRow[]>('/api/v1/loans/reservations'),
  });
  const assetsQuery = useQuery({
    queryKey: ['loans-assets-lookup'],
    queryFn: () => apiRequest<AssetLookup[]>('/api/v1/assets'),
    enabled: hasPermission('Assets.Read'),
  });
  const itemsQuery = useQuery({
    queryKey: ['loans-items-lookup'],
    queryFn: () => apiRequest<ItemLookup[]>('/api/v1/catalog/items'),
    enabled: hasPermission('Catalog.Read'),
  });
  const usersQuery = useQuery({
    queryKey: ['loans-users-directory'],
    queryFn: () => apiRequest<UserLookup[]>('/api/v1/users/directory'),
  });

  const onMutationError = (err: unknown) => {
    setNotice(null);
    setActionError(err instanceof Error ? err.message : strings.common.genericError);
  };

  const invalidateLoans = () => {
    void qc.invalidateQueries({ queryKey: ['loans-list'] });
    void qc.invalidateQueries({ queryKey: ['reservations-list'] });
    void qc.invalidateQueries({ queryKey: ['assets-list'] });
    void qc.invalidateQueries({ queryKey: ['dashboard-summary'] });
  };

  const checkout = useMutation({
    mutationFn: () =>
      apiRequest('/api/v1/loans/checkout', {
        method: 'POST',
        body: JSON.stringify({
          assetId: Number(checkoutForm.assetId),
          borrowerUserId: checkoutForm.borrowerUserId
            ? Number(checkoutForm.borrowerUserId)
            : session?.userId ?? null,
          dueAt: new Date(checkoutForm.dueAt).toISOString(),
          conditionOut: checkoutForm.conditionOut,
          note: checkoutForm.note,
        }),
      }),
    onSuccess: () => {
      setCheckoutOpen(false);
      setCheckoutForm({
        assetId: '',
        borrowerUserId: '',
        dueAt: defaultDueAt(),
        conditionOut: 'Good',
        note: '',
      });
      setActionError(null);
      setNotice('Item given out.');
      invalidateLoans();
    },
    onError: onMutationError,
  });

  const returnLoan = useMutation({
    mutationFn: () =>
      apiRequest(`/api/v1/loans/${returningLoan?.id}/return`, {
        method: 'POST',
        body: JSON.stringify(returnForm),
      }),
    onSuccess: () => {
      setReturningLoan(null);
      setReturnForm({ conditionIn: 'Good', note: '' });
      setActionError(null);
      setNotice('Item taken back.');
      invalidateLoans();
    },
    onError: onMutationError,
  });

  const cancelLoan = useMutation({
    mutationFn: (loan: LoanRow) => apiRequest<void>(`/api/v1/loans/${loan.id}`, { method: 'DELETE' }),
    onSuccess: () => {
      setActionError(null);
      setNotice('Loan cancelled.');
      invalidateLoans();
    },
    onError: onMutationError,
  });

  const createReservation = useMutation({
    mutationFn: () =>
      apiRequest('/api/v1/loans/reservations', {
        method: 'POST',
        body: JSON.stringify({
          assetId: Number(reservationForm.assetId),
          fromDate: new Date(reservationForm.fromDate).toISOString(),
          toDate: new Date(reservationForm.toDate).toISOString(),
        }),
      }),
    onSuccess: () => {
      setReservationOpen(false);
      setActionError(null);
      setNotice('Reservation saved.');
      invalidateLoans();
    },
    onError: onMutationError,
  });

  const cancelReservation = useMutation({
    mutationFn: (reservation: ReservationRow) =>
      apiRequest<void>(`/api/v1/loans/reservations/${reservation.id}`, { method: 'DELETE' }),
    onSuccess: () => {
      setActionError(null);
      invalidateLoans();
    },
    onError: onMutationError,
  });

  if (loansQuery.isLoading) return <LoadingState />;
  if (loansQuery.error) return <ErrorBanner message={strings.loans.loadError} />;

  const assetMap = new Map((assetsQuery.data ?? []).map((a) => [a.id, a]));
  const itemMap = new Map((itemsQuery.data ?? []).map((i) => [i.id, i]));
  const userMap = new Map((usersQuery.data ?? []).map((u) => [u.id, u.fullName]));

  const availableAssets = (assetsQuery.data ?? []).filter((a) => a.status === 'Available');
  const term = search.trim().toLowerCase();

  const filteredLoans = (loansQuery.data ?? []).filter((loan) => {
    if (!term) return true;
    const title = resolveAssetTitle(loan.assetId).toLowerCase();
    const borrower = (userMap.get(loan.borrowerUserId) ?? '').toLowerCase();
    return title.includes(term) || borrower.includes(term) || loan.note.toLowerCase().includes(term);
  });

  function resolveAssetTitle(assetId: number): string {
    const asset = assetMap.get(assetId);
    if (!asset) return strings.nav.assets.label;
    const item = itemMap.get(asset.itemId);
    return item ? `${item.name} (${asset.assetTag})` : asset.assetTag;
  }

  function resolveBorrower(borrowerUserId: number): string {
    if (session?.userId === borrowerUserId) {
      return strings.common.youLabel;
    }
    return userMap.get(borrowerUserId) ?? strings.common.staffMemberFallback;
  }

  return (
    <div className="space-y-6">
      <ModuleHeader
        eyebrow={strings.loans.eyebrow}
        title={strings.loans.title}
        description={
          hasPermission('Loans.ReadUnit') ? strings.loans.unitSubtitle : strings.loans.selfSubtitle
        }
        actions={
          <Button
            icon={<HandCoins className="h-4 w-4" />}
            onClick={() => setCheckoutOpen(true)}
            disabled={availableAssets.length === 0}
          >
            {canIssue ? 'Give out item' : 'Borrow item'}
          </Button>
        }
      />

      {actionError && <ErrorBanner message={actionError} />}
      {notice && (
        <Notice tone="success" onDismiss={() => setNotice(null)}>
          {notice}
        </Notice>
      )}

      <div className="flex flex-wrap items-center justify-between gap-3">
        <Tabs
          active={activeTab}
          onChange={setActiveTab}
          tabs={[
            { id: 'loans', label: 'Borrowed items', count: loansQuery.data?.length },
            { id: 'reservations', label: 'Reservations', count: reservationsQuery.data?.length },
          ]}
        />
        <div className="w-56">
          <TextInput
            value={search}
            onChange={(e) => setSearch(e.target.value)}
            placeholder="Search borrowed items..."
          />
        </div>
      </div>

      {activeTab === 'loans' && (
        <Panel title={strings.loans.listTitle} subtitle={strings.loans.listSubtitle}>
          {filteredLoans.length === 0 ? (
            <EmptyState title={strings.loans.emptyLoans} icon={<HandCoins className="h-6 w-6" />} />
          ) : (
            <div className="space-y-3">
              {filteredLoans.map((loan) => {
                const lateText =
                  loan.status === 'Open' || loan.status === 'Overdue'
                    ? formatDaysLate(loan.dueAt)
                    : null;
                const isOpen = loan.status === 'Open' || loan.status === 'Overdue';
                return (
                  <div
                    key={loan.id}
                    className="flex flex-wrap items-center justify-between gap-4 rounded-xl border border-slate-200 p-4 transition hover:border-slate-300"
                  >
                    <div>
                      <div className="flex flex-wrap items-center gap-2.5">
                        <span className="text-sm font-bold text-slate-900">
                          {resolveAssetTitle(loan.assetId)}
                        </span>
                        <StatusBadge
                          label={mapLabel(enumLabels.loanStatus, loan.status)}
                          tone={statusToneFor(loan.status)}
                        />
                      </div>
                      <p className="mt-1 text-sm text-slate-600">{loan.note}</p>
                      <div className="mt-1 text-sm text-slate-500">
                        {strings.loans.personBorrowingLabel} {resolveBorrower(loan.borrowerUserId)} •{' '}
                        {strings.loans.conditionOutLabel}{' '}
                        {mapLabel(enumLabels.condition, loan.conditionOut)}
                        {loan.conditionIn && <> • Returned as {mapLabel(enumLabels.condition, loan.conditionIn)}</>}
                      </div>
                    </div>
                    <div className="flex flex-wrap items-center gap-4">
                      <div className="text-right font-mono text-sm text-slate-600">
                        <div>
                          {strings.loans.givenOutOnLabel} {formatShortDate(loan.issuedAt)}
                        </div>
                        <div className="font-semibold text-slate-900">{formatDueDate(loan.dueAt)}</div>
                        {lateText && <div className="font-semibold text-rose-700">{lateText}</div>}
                      </div>
                      {isOpen && canIssue && (
                        <div className="flex gap-2">
                          <Button
                            size="sm"
                            variant="success"
                            icon={<Undo2 className="h-3.5 w-3.5" />}
                            onClick={() => {
                              setReturningLoan(loan);
                              setReturnForm({ conditionIn: 'Good', note: '' });
                            }}
                          >
                            Take back
                          </Button>
                          <Button
                            size="sm"
                            variant="danger"
                            icon={<XCircle className="h-3.5 w-3.5" />}
                            onClick={() => cancelLoan.mutate(loan)}
                          >
                            Cancel
                          </Button>
                        </div>
                      )}
                    </div>
                  </div>
                );
              })}
            </div>
          )}
        </Panel>
      )}

      {activeTab === 'reservations' && (
        <Panel
          title="Reservations"
          subtitle="Book equipment in advance."
          right={
            <Button
              size="sm"
              icon={<Plus className="h-3.5 w-3.5" />}
              onClick={() => {
                setReservationForm({
                  assetId: String((assetsQuery.data ?? [])[0]?.id ?? ''),
                  fromDate: defaultFromDate(),
                  toDate: defaultToDate(),
                });
                setReservationOpen(true);
              }}
            >
              Reserve equipment
            </Button>
          }
        >
          {(reservationsQuery.data ?? []).length === 0 ? (
            <EmptyState title="No reservations yet." icon={<CalendarClock className="h-6 w-6" />} />
          ) : (
            <div className="space-y-2.5">
              {(reservationsQuery.data ?? []).map((reservation) => (
                <div
                  key={reservation.id}
                  className="flex flex-wrap items-center justify-between gap-3 rounded-xl border border-slate-200 p-3.5"
                >
                  <div className="flex items-center gap-2.5">
                    <CalendarClock className="h-4 w-4 text-indigo-600" />
                    <div>
                      <div className="text-sm font-semibold text-slate-900">
                        {resolveAssetTitle(reservation.assetId)}
                      </div>
                      <div className="text-xs text-slate-500">
                        {formatShortDate(reservation.fromDate)} → {formatShortDate(reservation.toDate)} •{' '}
                        {userMap.get(reservation.userId) ?? strings.common.staffMemberFallback}
                      </div>
                    </div>
                  </div>
                  <div className="flex items-center gap-2">
                    <StatusBadge label={reservation.status} tone={statusToneFor(reservation.status)} />
                    <Button
                      size="sm"
                      variant="danger"
                      icon={<XCircle className="h-3.5 w-3.5" />}
                      onClick={() => cancelReservation.mutate(reservation)}
                    >
                      Cancel
                    </Button>
                  </div>
                </div>
              ))}
            </div>
          )}
        </Panel>
      )}

      <Modal
        open={checkoutOpen}
        title={canIssue ? 'Give out an item' : 'Borrow an item'}
        subtitle="Only equipment that is available can be given out."
        onClose={() => setCheckoutOpen(false)}
        footer={
          <>
            <Button variant="secondary" onClick={() => setCheckoutOpen(false)}>
              {strings.common.cancel}
            </Button>
            <Button onClick={() => checkout.mutate()} loading={checkout.isPending} disabled={!checkoutForm.assetId}>
              Give out
            </Button>
          </>
        }
      >
        <div className="grid gap-3 sm:grid-cols-2">
          <div className="sm:col-span-2">
            <Field label="Equipment" required>
              <SelectInput
                value={checkoutForm.assetId}
                onChange={(e) => setCheckoutForm({ ...checkoutForm, assetId: e.target.value })}
              >
                <option value="">Choose available equipment</option>
                {availableAssets.map((asset) => (
                  <option key={asset.id} value={asset.id}>
                    {resolveAssetTitle(asset.id)}
                  </option>
                ))}
              </SelectInput>
            </Field>
          </div>
          <Field label="Person borrowing" hint={canIssue ? undefined : 'You can only borrow for yourself.'}>
            <SelectInput
              disabled={!canIssue}
              value={checkoutForm.borrowerUserId}
              onChange={(e) => setCheckoutForm({ ...checkoutForm, borrowerUserId: e.target.value })}
            >
              <option value="">{session?.fullName ?? 'Me'}</option>
              {canIssue &&
                (usersQuery.data ?? [])
                  .filter((u) => u.id !== session?.userId)
                  .map((u) => (
                    <option key={u.id} value={u.id}>
                      {u.fullName} ({u.email})
                    </option>
                  ))}
            </SelectInput>
          </Field>
          <Field label="Due back on" required>
            <TextInput
              type="datetime-local"
              value={checkoutForm.dueAt}
              onChange={(e) => setCheckoutForm({ ...checkoutForm, dueAt: e.target.value })}
            />
          </Field>
          <Field label="Condition when given out">
            <SelectInput
              value={checkoutForm.conditionOut}
              onChange={(e) => setCheckoutForm({ ...checkoutForm, conditionOut: e.target.value })}
            >
              {Object.entries(enumLabels.condition).map(([key, label]) => (
                <option key={key} value={key}>
                  {label}
                </option>
              ))}
            </SelectInput>
          </Field>
          <div className="sm:col-span-2">
            <Field label="Note">
              <TextAreaInput
                rows={2}
                value={checkoutForm.note}
                onChange={(e) => setCheckoutForm({ ...checkoutForm, note: e.target.value })}
                placeholder="What is it for?"
              />
            </Field>
          </div>
        </div>
      </Modal>

      <Modal
        open={returningLoan !== null}
        title="Take back an item"
        subtitle={returningLoan ? resolveAssetTitle(returningLoan.assetId) : undefined}
        onClose={() => setReturningLoan(null)}
        footer={
          <>
            <Button variant="secondary" onClick={() => setReturningLoan(null)}>
              {strings.common.cancel}
            </Button>
            <Button
              variant="success"
              icon={<CheckCircle2 className="h-4 w-4" />}
              onClick={() => returnLoan.mutate()}
              loading={returnLoan.isPending}
            >
              Confirm return
            </Button>
          </>
        }
      >
        <div className="grid gap-3">
          <Field label="Condition when returned">
            <SelectInput
              value={returnForm.conditionIn}
              onChange={(e) => setReturnForm({ ...returnForm, conditionIn: e.target.value })}
            >
              {Object.entries(enumLabels.condition).map(([key, label]) => (
                <option key={key} value={key}>
                  {label}
                </option>
              ))}
            </SelectInput>
          </Field>
          <Field label="Note">
            <TextAreaInput
              rows={2}
              value={returnForm.note}
              onChange={(e) => setReturnForm({ ...returnForm, note: e.target.value })}
              placeholder="Any damage or missing parts?"
            />
          </Field>
          <p className="rounded-lg bg-slate-50 px-3 py-2 text-xs text-slate-600">
            A damaged item is moved to repair instead of being marked available.
          </p>
        </div>
      </Modal>

      <Modal
        open={reservationOpen}
        title="Reserve equipment"
        onClose={() => setReservationOpen(false)}
        footer={
          <>
            <Button variant="secondary" onClick={() => setReservationOpen(false)}>
              {strings.common.cancel}
            </Button>
            <Button onClick={() => createReservation.mutate()} loading={createReservation.isPending} disabled={!reservationForm.assetId}>
              Save reservation
            </Button>
          </>
        }
      >
        <div className="grid gap-3">
          <Field label="Equipment" required>
            <SelectInput
              value={reservationForm.assetId}
              onChange={(e) => setReservationForm({ ...reservationForm, assetId: e.target.value })}
            >
              <option value="">Choose equipment</option>
              {(assetsQuery.data ?? []).map((asset) => (
                <option key={asset.id} value={asset.id}>
                  {resolveAssetTitle(asset.id)}
                </option>
              ))}
            </SelectInput>
          </Field>
          <div className="grid gap-3 sm:grid-cols-2">
            <Field label="From" required>
              <TextInput
                type="datetime-local"
                value={reservationForm.fromDate}
                onChange={(e) => setReservationForm({ ...reservationForm, fromDate: e.target.value })}
              />
            </Field>
            <Field label="To" required>
              <TextInput
                type="datetime-local"
                value={reservationForm.toDate}
                onChange={(e) => setReservationForm({ ...reservationForm, toDate: e.target.value })}
              />
            </Field>
          </div>
        </div>
      </Modal>
    </div>
  );
}
