import { useState, type FormEvent } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Building2, MapPin, Plus } from 'lucide-react';
import { apiRequest } from '@/shared/api/httpClient';
import { useAuth } from '@/shared/auth/AuthContext';
import {
  ErrorBanner,
  LoadingState,
  ModuleHeader,
  Panel,
  StatusBadge,
} from '@/shared/ui/UiPrimitives';
import { enumLabels, mapLabel, strings } from '@/content/strings';

interface OrganizationItem {
  id: number;
  name: string;
  slug: string;
  isActive: boolean;
}

interface OrgUnitItem {
  id: number;
  parentId: number | null;
  name: string;
  code: string;
  unitType: string;
  path: string;
  depth: number;
}

interface LocationItem {
  id: number;
  orgUnitId: number;
  name: string;
  locationType: string;
  address: string;
  isStore: boolean;
}

export default function OrganizationPage() {
  const { hasPermission } = useAuth();
  const qc = useQueryClient();
  const [unitName, setUnitName] = useState('');
  const [unitCode, setUnitCode] = useState('');
  const [parentId, setParentId] = useState<string>('');
  const [unitType, setUnitType] = useState('Branch');
  const [formError, setFormError] = useState<string | null>(null);

  const orgsQuery = useQuery({
    queryKey: ['organizations'],
    queryFn: () => apiRequest<OrganizationItem[]>('/api/v1/organizations'),
  });
  const unitsQuery = useQuery({
    queryKey: ['org-units'],
    queryFn: () => apiRequest<OrgUnitItem[]>('/api/v1/organizations/units'),
  });
  const locationsQuery = useQuery({
    queryKey: ['org-locations'],
    queryFn: () => apiRequest<LocationItem[]>('/api/v1/organizations/locations'),
  });

  const createUnit = useMutation({
    mutationFn: (payload: { parentId: number | null; name: string; code: string; unitType: string }) =>
      apiRequest('/api/v1/organizations/units', {
        method: 'POST',
        body: JSON.stringify(payload),
      }),
    onSuccess: () => {
      setUnitName('');
      setUnitCode('');
      setFormError(null);
      void qc.invalidateQueries({ queryKey: ['org-units'] });
    },
    onError: () => setFormError(strings.organization.createError),
  });

  function handleCreateUnit(e: FormEvent) {
    e.preventDefault();
    createUnit.mutate({
      parentId: parentId ? Number(parentId) : null,
      name: unitName,
      code: unitCode,
      unitType,
    });
  }

  if (orgsQuery.isLoading || unitsQuery.isLoading) return <LoadingState />;
  if (orgsQuery.error) return <ErrorBanner message={strings.organization.loadError} />;

  const unitMap = new Map((unitsQuery.data ?? []).map((u) => [u.id, u.name]));

  return (
    <div className="space-y-6">
      <ModuleHeader
        eyebrow={strings.organization.eyebrow}
        title={strings.organization.title}
        description={strings.organization.description}
      />

      <div className="grid gap-6 lg:grid-cols-12">
        <div className="space-y-6 lg:col-span-7">
          <Panel
            title={strings.organization.treeTitle}
            subtitle={strings.organization.treeSubtitle}
          >
            {(unitsQuery.data ?? []).length === 0 ? (
              <p className="py-4 text-sm text-slate-500">{strings.organization.emptyUnits}</p>
            ) : (
              <div className="space-y-2">
                {(unitsQuery.data ?? []).map((u) => (
                  <div
                    key={u.id}
                    style={{ marginLeft: `${Math.min(u.depth, 4) * 20}px` }}
                    className="flex items-center justify-between rounded-xl border border-slate-200 bg-slate-50/60 px-3.5 py-2.5"
                  >
                    <div className="flex items-center gap-2.5">
                      <Building2 className="h-4 w-4 text-teal-700" />
                      <div>
                        <div className="text-sm font-semibold text-slate-900">{u.name}</div>
                        <div className="font-mono text-xs text-slate-500">{u.code}</div>
                      </div>
                    </div>
                    <StatusBadge
                      label={mapLabel(enumLabels.unitType, u.unitType)}
                      tone="teal"
                    />
                  </div>
                ))}
              </div>
            )}
          </Panel>

          <Panel title={strings.organization.locationsTitle}>
            {(locationsQuery.data ?? []).length === 0 ? (
              <p className="py-4 text-sm text-slate-500">{strings.organization.emptyLocations}</p>
            ) : (
              <div className="divide-y divide-slate-100">
                {(locationsQuery.data ?? []).map((loc) => (
                  <div
                    key={loc.id}
                    className="flex items-center justify-between py-2.5 first:pt-0 last:pb-0"
                  >
                    <div className="flex items-center gap-2.5">
                      <MapPin className="h-4 w-4 text-slate-400" />
                      <div>
                        <div className="text-sm font-semibold text-slate-900">{loc.name}</div>
                        <div className="text-xs text-slate-500">
                          {unitMap.get(loc.orgUnitId) ?? strings.common.unknownBranch} •{' '}
                          {loc.address}
                        </div>
                      </div>
                    </div>
                    <div className="flex items-center gap-2">
                      <StatusBadge
                        label={mapLabel(enumLabels.locationType, loc.locationType)}
                        tone="indigo"
                      />
                      {loc.isStore && (
                        <StatusBadge label={strings.organization.storeRoomBadge} tone="emerald" />
                      )}
                    </div>
                  </div>
                ))}
              </div>
            )}
          </Panel>
        </div>

        <div className="space-y-6 lg:col-span-5">
          <Panel title={strings.organization.orgsTitle}>
            <div className="space-y-2.5">
              {(orgsQuery.data ?? []).map((o) => (
                <div
                  key={o.id}
                  className="flex items-center justify-between rounded-lg border border-slate-200 p-3"
                >
                  <div className="text-sm font-bold text-slate-900">{o.name}</div>
                  <StatusBadge
                    label={
                      o.isActive
                        ? strings.organization.activeStatus
                        : strings.organization.inactiveStatus
                    }
                    tone="emerald"
                  />
                </div>
              ))}
            </div>
          </Panel>

          {hasPermission('Org.Manage') && (
            <Panel
              title={strings.organization.addBranchTitle}
              subtitle={strings.organization.addBranchSubtitle}
            >
              {formError && (
                <div className="mb-3">
                  <ErrorBanner message={formError} />
                </div>
              )}
              <form onSubmit={handleCreateUnit} className="space-y-3">
                <div>
                  <label className="text-xs font-semibold text-slate-600">
                    {strings.organization.parentLabel}
                  </label>
                  <select
                    value={parentId}
                    onChange={(e) => setParentId(e.target.value)}
                    className="mt-1 w-full rounded-lg border border-slate-300 px-3 py-2 text-sm"
                  >
                    <option value="">{strings.organization.parentRootOption}</option>
                    {(unitsQuery.data ?? []).map((u) => (
                      <option key={u.id} value={u.id}>
                        {u.name} ({u.code})
                      </option>
                    ))}
                  </select>
                </div>
                <div className="grid grid-cols-2 gap-3">
                  <div>
                    <label className="text-xs font-semibold text-slate-600">
                      {strings.organization.nameLabel}
                    </label>
                    <input
                      required
                      value={unitName}
                      onChange={(e) => setUnitName(e.target.value)}
                      className="mt-1 w-full rounded-lg border border-slate-300 px-3 py-2 text-sm"
                      placeholder={strings.organization.namePlaceholder}
                    />
                  </div>
                  <div>
                    <label className="text-xs font-semibold text-slate-600">
                      {strings.organization.codeLabel}
                    </label>
                    <input
                      required
                      value={unitCode}
                      onChange={(e) => setUnitCode(e.target.value)}
                      className="mt-1 w-full rounded-lg border border-slate-300 px-3 py-2 font-mono text-sm"
                      placeholder={strings.organization.codePlaceholder}
                    />
                  </div>
                </div>
                <div>
                  <label className="text-xs font-semibold text-slate-600">
                    {strings.organization.typeLabel}
                  </label>
                  <select
                    value={unitType}
                    onChange={(e) => setUnitType(e.target.value)}
                    className="mt-1 w-full rounded-lg border border-slate-300 px-3 py-2 text-sm"
                  >
                    <option value="HeadOffice">{enumLabels.unitType.HeadOffice}</option>
                    <option value="Region">{enumLabels.unitType.Region}</option>
                    <option value="Branch">{enumLabels.unitType.Branch}</option>
                    <option value="Department">{enumLabels.unitType.Department}</option>
                  </select>
                </div>
                <button
                  type="submit"
                  disabled={createUnit.isPending}
                  className="inline-flex w-full items-center justify-center gap-1.5 rounded-lg bg-slate-900 px-4 py-2 text-sm font-semibold text-white hover:bg-teal-700 disabled:opacity-50"
                >
                  <Plus className="h-4 w-4" />
                  {createUnit.isPending
                    ? strings.organization.savingButton
                    : strings.organization.saveButton}
                </button>
              </form>
            </Panel>
          )}
        </div>
      </div>
    </div>
  );
}
