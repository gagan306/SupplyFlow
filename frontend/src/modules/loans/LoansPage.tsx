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
  issuedAt: string;
  dueAt: string;
  status: string;
  conditionOut: string;
  note: string;
}

interface AssetLookup {
  id: number;
  itemId: number;
  assetTag: string;
}

interface ItemLookup {
  id: number;
  name: string;
  sku: string;
}

interface UserLookup {
  id: number;
  fullName: string;
}

export default function LoansPage() {
  const { hasPermission, session } = useAuth();
  const loansQuery = useQuery({
    queryKey: ['loans-list'],
    queryFn: () => apiRequest<LoanRow[]>('/api/v1/loans'),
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
    queryKey: ['loans-users-lookup'],
    queryFn: () => apiRequest<UserLookup[]>('/api/v1/users'),
    enabled: hasPermission('Users.Manage'),
  });

  if (loansQuery.isLoading) return <LoadingState />;
  if (loansQuery.error) return <ErrorBanner message={strings.loans.loadError} />;

  const assetMap = new Map((assetsQuery.data ?? []).map((a) => [a.id, a]));
  const itemMap = new Map((itemsQuery.data ?? []).map((i) => [i.id, i]));
  const userMap = new Map((usersQuery.data ?? []).map((u) => [u.id, u.fullName]));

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
          hasPermission('Loans.ReadUnit')
            ? strings.loans.unitSubtitle
            : strings.loans.selfSubtitle
        }
      />

      <Panel title={strings.loans.listTitle} subtitle={strings.loans.listSubtitle}>
        {(loansQuery.data ?? []).length === 0 ? (
          <p className="py-6 text-center text-sm text-slate-500">{strings.loans.emptyLoans}</p>
        ) : (
          <div className="space-y-3">
            {(loansQuery.data ?? []).map((loan) => {
              const lateText =
                loan.status === 'Open' || loan.status === 'Overdue'
                  ? formatDaysLate(loan.dueAt)
                  : null;
              return (
                <div
                  key={loan.id}
                  className="flex flex-wrap items-center justify-between gap-4 rounded-xl border border-slate-200 p-4"
                >
                  <div>
                    <div className="flex items-center gap-2.5">
                      <span className="text-sm font-bold text-slate-900">
                        {resolveAssetTitle(loan.assetId)}
                      </span>
                      <StatusBadge
                        label={mapLabel(enumLabels.loanStatus, loan.status)}
                        tone={statusToneFor(loan.status)}
                      />
                    </div>
                    <p className="mt-1 text-xs text-slate-600">{loan.note}</p>
                    <div className="mt-1 text-xs text-slate-500">
                      {strings.loans.personBorrowingLabel} {resolveBorrower(loan.borrowerUserId)} •{' '}
                      {strings.loans.conditionOutLabel}{' '}
                      {mapLabel(enumLabels.condition, loan.conditionOut)}
                    </div>
                  </div>
                  <div className="text-right font-mono text-xs text-slate-600">
                    <div>
                      {strings.loans.givenOutOnLabel} {formatShortDate(loan.issuedAt)}
                    </div>
                    <div className="font-semibold text-slate-900">{formatDueDate(loan.dueAt)}</div>
                    {lateText && <div className="font-semibold text-rose-700">{lateText}</div>}
                  </div>
                </div>
              );
            })}
          </div>
        )}
      </Panel>
    </div>
  );
}
