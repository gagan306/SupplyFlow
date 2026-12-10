import { useState, type FormEvent } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Building2, MapPin, Pencil, Plus, Trash2, UserPlus } from 'lucide-react';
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
  SelectInput,
  StatusBadge,
  Tabs,
  TextInput,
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
  isActive: boolean;
}

interface LocationItem {
  id: number;
  orgUnitId: number;
  name: string;
  locationType: string;
  address: string;
  isStore: boolean;
  isActive: boolean;
}

interface UserRow {
  id: number;
  fullName: string;
  email: string;
  employeeCode: string;
  organizationId: number | null;
  orgUnitId: number | null;
  isActive: boolean;
  unitRoles: { id: number; organizationId: number; orgUnitId: number; roleName: string }[];
}

interface DeleteTarget {
  type: 'unit' | 'location' | 'user' | 'org';
  id: number;
  label: string;
}

const ROLE_OPTIONS = ['OrganizationAdmin', 'UnitManager', 'StoreKeeper', 'Staff'];

const emptyUnitForm = { name: '', code: '', parentId: '', unitType: 'Branch', isActive: true };
const emptyLocationForm = {
  name: '',
  orgUnitId: '',
  locationType: 'BranchStore',
  address: '',
  isStore: true,
  isActive: true,
};
const emptyUserForm = {
  email: '',
  password: '',
  fullName: '',
  employeeCode: '',
  orgUnitId: '',
  roleName: 'Staff',
  isActive: true,
};

export default function OrganizationPage() {
  const { hasPermission, session, switchUnitContext } = useAuth();
  const qc = useQueryClient();
  const canManageOrg = hasPermission('Org.Manage');
  const canManageUsers = hasPermission('Users.Manage');
  const isPlatformAdmin = session?.isPlatformAdmin === true;

  const [activeTab, setActiveTab] = useState('structure');
  const [actionError, setActionError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);

  const [unitModalOpen, setUnitModalOpen] = useState(false);
  const [editingUnit, setEditingUnit] = useState<OrgUnitItem | null>(null);
  const [unitForm, setUnitForm] = useState(emptyUnitForm);

  const [locationModalOpen, setLocationModalOpen] = useState(false);
  const [editingLocation, setEditingLocation] = useState<LocationItem | null>(null);
  const [locationForm, setLocationForm] = useState(emptyLocationForm);

  const [userModalOpen, setUserModalOpen] = useState(false);
  const [editingUser, setEditingUser] = useState<UserRow | null>(null);
  const [userForm, setUserForm] = useState(emptyUserForm);
  const [grantForm, setGrantForm] = useState({ orgUnitId: '', roleName: 'Staff' });

  const [orgModalOpen, setOrgModalOpen] = useState(false);
  const [editingOrg, setEditingOrg] = useState<OrganizationItem | null>(null);
  const [orgForm, setOrgForm] = useState({ name: '', slug: '', isActive: true });

  const [deleteTarget, setDeleteTarget] = useState<DeleteTarget | null>(null);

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
  const usersQuery = useQuery({
    queryKey: ['org-users'],
    queryFn: () => apiRequest<UserRow[]>('/api/v1/users?includeInactive=true'),
    enabled: canManageUsers,
  });

  const onMutationError = (err: unknown) => {
    setNotice(null);
    setActionError(err instanceof Error ? err.message : strings.common.genericError);
  };

  const invalidateOrg = () => {
    void qc.invalidateQueries({ queryKey: ['organizations'] });
    void qc.invalidateQueries({ queryKey: ['org-units'] });
    void qc.invalidateQueries({ queryKey: ['org-locations'] });
    void qc.invalidateQueries({ queryKey: ['org-users'] });
    void qc.invalidateQueries({ queryKey: ['dashboard-summary'] });
  };

  const saveUnit = useMutation({
    mutationFn: () => {
      const payload = {
        parentId: unitForm.parentId ? Number(unitForm.parentId) : null,
        name: unitForm.name,
        code: unitForm.code,
        unitType: unitForm.unitType,
        isActive: unitForm.isActive,
      };
      return editingUnit
        ? apiRequest(`/api/v1/organizations/units/${editingUnit.id}`, {
            method: 'PUT',
            body: JSON.stringify(payload),
          })
        : apiRequest('/api/v1/organizations/units', {
            method: 'POST',
            body: JSON.stringify(payload),
          });
    },
    onSuccess: () => {
      setUnitModalOpen(false);
      setEditingUnit(null);
      setUnitForm(emptyUnitForm);
      setActionError(null);
      setNotice(editingUnit ? 'Branch updated.' : 'Branch added.');
      invalidateOrg();
    },
    onError: onMutationError,
  });

  const saveLocation = useMutation({
    mutationFn: () => {
      const payload = {
        orgUnitId: Number(locationForm.orgUnitId),
        name: locationForm.name,
        locationType: locationForm.locationType,
        address: locationForm.address,
        isStore: locationForm.isStore,
        isActive: locationForm.isActive,
      };
      return editingLocation
        ? apiRequest(`/api/v1/organizations/locations/${editingLocation.id}`, {
            method: 'PUT',
            body: JSON.stringify(payload),
          })
        : apiRequest('/api/v1/organizations/locations', {
            method: 'POST',
            body: JSON.stringify(payload),
          });
    },
    onSuccess: () => {
      setLocationModalOpen(false);
      setEditingLocation(null);
      setLocationForm(emptyLocationForm);
      setActionError(null);
      setNotice(editingLocation ? 'Store room updated.' : 'Store room added.');
      invalidateOrg();
    },
    onError: onMutationError,
  });

  const saveUser = useMutation({
    mutationFn: () => {
      if (editingUser) {
        return apiRequest(`/api/v1/users/${editingUser.id}`, {
          method: 'PUT',
          body: JSON.stringify({
            fullName: userForm.fullName,
            employeeCode: userForm.employeeCode,
            orgUnitId: userForm.orgUnitId ? Number(userForm.orgUnitId) : null,
            isActive: userForm.isActive,
          }),
        });
      }
      return apiRequest('/api/v1/users', {
        method: 'POST',
        body: JSON.stringify({
          email: userForm.email,
          password: userForm.password,
          fullName: userForm.fullName,
          employeeCode: userForm.employeeCode,
          organizationId: session?.organizationId ?? null,
          orgUnitId: userForm.orgUnitId ? Number(userForm.orgUnitId) : null,
          roleName: userForm.roleName,
        }),
      });
    },
    onSuccess: () => {
      setUserModalOpen(false);
      setEditingUser(null);
      setUserForm(emptyUserForm);
      setActionError(null);
      setNotice(editingUser ? 'Person updated.' : 'Person added.');
      invalidateOrg();
    },
    onError: onMutationError,
  });

  const saveOrg = useMutation({
    mutationFn: () =>
      editingOrg
        ? apiRequest(`/api/v1/organizations/${editingOrg.id}`, {
            method: 'PUT',
            body: JSON.stringify({ name: orgForm.name, isActive: orgForm.isActive }),
          })
        : apiRequest('/api/v1/organizations', {
            method: 'POST',
            body: JSON.stringify({ name: orgForm.name, slug: orgForm.slug }),
          }),
    onSuccess: () => {
      setOrgModalOpen(false);
      setEditingOrg(null);
      setOrgForm({ name: '', slug: '', isActive: true });
      setActionError(null);
      setNotice(editingOrg ? 'Organization updated.' : 'Organization added.');
      invalidateOrg();
    },
    onError: onMutationError,
  });

  const grantUnitRole = useMutation({
    mutationFn: () =>
      apiRequest(`/api/v1/users/${editingUser?.id}/unit-roles`, {
        method: 'POST',
        body: JSON.stringify({
          organizationId: session?.organizationId,
          orgUnitId: Number(grantForm.orgUnitId),
          roleName: grantForm.roleName,
        }),
      }),
    onSuccess: () => {
      setActionError(null);
      setNotice('Role granted.');
      setGrantForm({ orgUnitId: '', roleName: 'Staff' });
      invalidateOrg();
    },
    onError: onMutationError,
  });

  const revokeUnitRole = useMutation({
    mutationFn: (roleId: number) =>
      apiRequest<void>(`/api/v1/users/${editingUser?.id}/unit-roles/${roleId}`, { method: 'DELETE' }),
    onSuccess: () => {
      setActionError(null);
      setNotice('Role removed.');
      invalidateOrg();
    },
    onError: onMutationError,
  });

  const deleteRecord = useMutation({
    mutationFn: (target: DeleteTarget) => {
      const paths = {
        unit: `/api/v1/organizations/units/${target.id}`,
        location: `/api/v1/organizations/locations/${target.id}`,
        user: `/api/v1/users/${target.id}`,
        org: `/api/v1/organizations/${target.id}`,
      };
      return apiRequest<void>(paths[target.type], { method: 'DELETE' });
    },
    onSuccess: () => {
      setDeleteTarget(null);
      setActionError(null);
      setNotice('Record deleted.');
      invalidateOrg();
    },
    onError: (err) => {
      setDeleteTarget(null);
      onMutationError(err);
    },
  });

  if (orgsQuery.isLoading || unitsQuery.isLoading) return <LoadingState />;
  if (orgsQuery.error) return <ErrorBanner message={strings.organization.loadError} />;

  const unitMap = new Map((unitsQuery.data ?? []).map((u) => [u.id, u]));

  function openCreateUnit() {
    setEditingUnit(null);
    setUnitForm(emptyUnitForm);
    setUnitModalOpen(true);
  }

  function openEditUnit(unit: OrgUnitItem) {
    setEditingUnit(unit);
    setUnitForm({
      name: unit.name,
      code: unit.code,
      parentId: unit.parentId ? String(unit.parentId) : '',
      unitType: unit.unitType,
      isActive: unit.isActive,
    });
    setUnitModalOpen(true);
  }

  function openCreateLocation() {
    setEditingLocation(null);
    setLocationForm({
      ...emptyLocationForm,
      orgUnitId: String(unitsQuery.data?.[0]?.id ?? ''),
    });
    setLocationModalOpen(true);
  }

  function openEditLocation(loc: LocationItem) {
    setEditingLocation(loc);
    setLocationForm({
      name: loc.name,
      orgUnitId: String(loc.orgUnitId),
      locationType: loc.locationType,
      address: loc.address,
      isStore: loc.isStore,
      isActive: loc.isActive,
    });
    setLocationModalOpen(true);
  }

  function openCreateUser() {
    setEditingUser(null);
    setUserForm({
      ...emptyUserForm,
      orgUnitId: String(unitsQuery.data?.[0]?.id ?? ''),
    });
    setUserModalOpen(true);
  }

  function openEditUser(user: UserRow) {
    setEditingUser(user);
    setUserForm({
      email: user.email,
      password: '',
      fullName: user.fullName,
      employeeCode: user.employeeCode,
      orgUnitId: user.orgUnitId ? String(user.orgUnitId) : '',
      roleName: user.unitRoles[0]?.roleName ?? 'Staff',
      isActive: user.isActive,
    });
    setUserModalOpen(true);
  }

  const tabs = [
    { id: 'structure', label: 'Structure', count: unitsQuery.data?.length },
    { id: 'locations', label: 'Store rooms', count: locationsQuery.data?.length },
    ...(canManageUsers ? [{ id: 'people', label: 'People', count: usersQuery.data?.length }] : []),
    { id: 'organizations', label: 'Organizations', count: orgsQuery.data?.length },
  ];

  return (
    <div className="space-y-6">
      <ModuleHeader
        eyebrow={strings.organization.eyebrow}
        title={strings.organization.title}
        description={strings.organization.description}
      />

      {actionError && <ErrorBanner message={actionError} />}
      {notice && (
        <Notice tone="success" onDismiss={() => setNotice(null)}>
          {notice}
        </Notice>
      )}

      <Tabs tabs={tabs} active={activeTab} onChange={setActiveTab} />

      {activeTab === 'structure' && (
        <Panel
          title={strings.organization.treeTitle}
          subtitle={strings.organization.treeSubtitle}
          right={
            canManageOrg &&
            session?.organizationId && (
              <Button size="sm" icon={<Plus className="h-3.5 w-3.5" />} onClick={openCreateUnit}>
                Add branch
              </Button>
            )
          }
        >
          {!session?.organizationId && (
            <p className="mb-3 rounded-lg border border-amber-200 bg-amber-50 px-3 py-2 text-xs text-amber-900">
              Pick an organization in the Organizations tab first to add branches and store rooms.
            </p>
          )}
          {(unitsQuery.data ?? []).length === 0 ? (
            <EmptyState title={strings.organization.emptyUnits} icon={<Building2 className="h-6 w-6" />} />
          ) : (
            <div className="space-y-2">
              {(unitsQuery.data ?? []).map((u) => (
                <div
                  key={u.id}
                  style={{ marginLeft: `${Math.min(u.depth, 4) * 20}px` }}
                  className={`flex flex-wrap items-center justify-between gap-2 rounded-xl border px-3.5 py-2.5 ${
                    u.isActive ? 'border-slate-200 bg-slate-50/60' : 'border-slate-200 bg-white opacity-60'
                  }`}
                >
                  <div className="flex items-center gap-2.5">
                    <Building2 className="h-4 w-4 text-teal-700" />
                    <div>
                      <div className="flex items-center gap-2 text-sm font-semibold text-slate-900">
                        {u.name}
                        {!u.isActive && <StatusBadge label={strings.common.inactive} tone="slate" />}
                      </div>
                      <div className="font-mono text-xs text-slate-500">
                        {u.code} • {u.path}
                      </div>
                    </div>
                  </div>
                  <div className="flex items-center gap-1.5">
                    <StatusBadge label={mapLabel(enumLabels.unitType, u.unitType)} tone="teal" />
                    {canManageOrg && (
                      <>
                        <button
                          type="button"
                          onClick={() => openEditUnit(u)}
                          className="rounded-lg p-1.5 text-slate-500 hover:bg-teal-50 hover:text-teal-700"
                          aria-label={`Edit ${u.name}`}
                        >
                          <Pencil className="h-3.5 w-3.5" />
                        </button>
                        <button
                          type="button"
                          onClick={() => setDeleteTarget({ type: 'unit', id: u.id, label: u.name })}
                          className="rounded-lg p-1.5 text-slate-500 hover:bg-rose-50 hover:text-rose-700"
                          aria-label={`Delete ${u.name}`}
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
      )}

      {activeTab === 'locations' && (
        <Panel
          title={strings.organization.locationsTitle}
          subtitle="Physical places where stock and equipment live."
          right={
            canManageOrg && (
              <Button size="sm" icon={<Plus className="h-3.5 w-3.5" />} onClick={openCreateLocation}>
                Add store room
              </Button>
            )
          }
        >
          {(locationsQuery.data ?? []).length === 0 ? (
            <EmptyState title={strings.organization.emptyLocations} icon={<MapPin className="h-6 w-6" />} />
          ) : (
            <div className="divide-y divide-slate-100">
              {(locationsQuery.data ?? []).map((loc) => (
                <div
                  key={loc.id}
                  className={`flex flex-wrap items-center justify-between gap-2 py-2.5 first:pt-0 last:pb-0 ${loc.isActive ? '' : 'opacity-60'}`}
                >
                  <div className="flex items-center gap-2.5">
                    <MapPin className="h-4 w-4 text-slate-400" />
                    <div>
                      <div className="text-sm font-semibold text-slate-900">{loc.name}</div>
                      <div className="text-xs text-slate-500">
                        {unitMap.get(loc.orgUnitId)?.name ?? strings.common.unknownBranch} • {loc.address}
                      </div>
                    </div>
                  </div>
                  <div className="flex items-center gap-1.5">
                    <StatusBadge label={mapLabel(enumLabels.locationType, loc.locationType)} tone="indigo" />
                    {loc.isStore && <StatusBadge label={strings.organization.storeRoomBadge} tone="emerald" />}
                    {canManageOrg && (
                      <>
                        <button
                          type="button"
                          onClick={() => openEditLocation(loc)}
                          className="rounded-lg p-1.5 text-slate-500 hover:bg-teal-50 hover:text-teal-700"
                          aria-label={`Edit ${loc.name}`}
                        >
                          <Pencil className="h-3.5 w-3.5" />
                        </button>
                        <button
                          type="button"
                          onClick={() => setDeleteTarget({ type: 'location', id: loc.id, label: loc.name })}
                          className="rounded-lg p-1.5 text-slate-500 hover:bg-rose-50 hover:text-rose-700"
                          aria-label={`Delete ${loc.name}`}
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
      )}

      {activeTab === 'people' && canManageUsers && (
        <Panel
          title="People in your organization"
          subtitle="Add staff, set their branch, and grant a role."
          right={
            <Button size="sm" icon={<UserPlus className="h-3.5 w-3.5" />} onClick={openCreateUser}>
              Add person
            </Button>
          }
        >
          {(usersQuery.data ?? []).length === 0 ? (
            <EmptyState title="No people added yet." />
          ) : (
            <div className="overflow-x-auto">
              <table className="w-full text-left text-sm">
                <thead>
                  <tr className="border-b border-slate-200 text-xs text-slate-500">
                    <th className="pb-2.5 font-semibold">Person</th>
                    <th className="pb-2.5 font-semibold">Branch</th>
                    <th className="pb-2.5 font-semibold">Role</th>
                    <th className="pb-2.5 font-semibold">Status</th>
                    <th className="pb-2.5 text-right font-semibold">Actions</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-slate-100">
                  {(usersQuery.data ?? []).map((user) => (
                    <tr key={user.id} className="hover:bg-slate-50/80">
                      <td className="py-3">
                        <div className="font-semibold text-slate-900">{user.fullName}</div>
                        <div className="text-xs text-slate-500">
                          {user.email} • {user.employeeCode}
                        </div>
                      </td>
                      <td className="py-3 text-xs text-slate-600">
                        {user.orgUnitId ? unitMap.get(user.orgUnitId)?.name ?? strings.common.unknownBranch : strings.common.noneDash}
                      </td>
                      <td className="py-3">
                        {user.unitRoles.length === 0 ? (
                          <span className="text-xs text-slate-400">No role</span>
                        ) : (
                          <div className="flex flex-wrap gap-1">
                            {user.unitRoles.map((role) => (
                              <StatusBadge key={role.id} label={role.roleName} tone="indigo" />
                            ))}
                          </div>
                        )}
                      </td>
                      <td className="py-3">
                        <StatusBadge
                          label={user.isActive ? strings.common.active : strings.common.inactive}
                          tone={user.isActive ? 'emerald' : 'slate'}
                        />
                      </td>
                      <td className="py-3">
                        <div className="flex justify-end gap-1">
                          <button
                            type="button"
                            onClick={() => openEditUser(user)}
                            className="rounded-lg p-1.5 text-slate-500 hover:bg-teal-50 hover:text-teal-700"
                            aria-label={`Edit ${user.fullName}`}
                          >
                            <Pencil className="h-3.5 w-3.5" />
                          </button>
                          <button
                            type="button"
                            onClick={() => setDeleteTarget({ type: 'user', id: user.id, label: user.fullName })}
                            className="rounded-lg p-1.5 text-slate-500 hover:bg-rose-50 hover:text-rose-700"
                            aria-label={`Delete ${user.fullName}`}
                          >
                            <Trash2 className="h-3.5 w-3.5" />
                          </button>
                        </div>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </Panel>
      )}

      {activeTab === 'organizations' && (
        <Panel
          title={strings.organization.orgsTitle}
          right={
            isPlatformAdmin && (
              <Button
                size="sm"
                icon={<Plus className="h-3.5 w-3.5" />}
                onClick={() => {
                  setEditingOrg(null);
                  setOrgForm({ name: '', slug: '', isActive: true });
                  setOrgModalOpen(true);
                }}
              >
                Add organization
              </Button>
            )
          }
        >
          <div className="grid gap-3 sm:grid-cols-2">
            {(orgsQuery.data ?? []).map((o) => (
              <div
                key={o.id}
                className={`rounded-xl border p-4 ${o.isActive ? 'border-slate-200' : 'border-slate-200 opacity-60'}`}
              >
                <div className="flex items-start justify-between gap-2">
                  <div>
                    <div className="text-sm font-bold text-slate-900">{o.name}</div>
                    <div className="font-mono text-xs text-slate-500">{o.slug}</div>
                  </div>
                  <StatusBadge
                    label={o.isActive ? strings.organization.activeStatus : strings.organization.inactiveStatus}
                    tone={o.isActive ? 'emerald' : 'slate'}
                  />
                </div>
                <div className="mt-3 flex flex-wrap gap-2">
                  {isPlatformAdmin && (
                    <Button
                      size="sm"
                      variant="secondary"
                      onClick={() =>
                        void switchUnitContext(o.id, null).then(() => qc.invalidateQueries())
                      }
                    >
                      Work in this organization
                    </Button>
                  )}
                  {isPlatformAdmin && (
                    <>
                      <Button
                        size="sm"
                        variant="ghost"
                        icon={<Pencil className="h-3.5 w-3.5" />}
                        onClick={() => {
                          setEditingOrg(o);
                          setOrgForm({ name: o.name, slug: o.slug, isActive: o.isActive });
                          setOrgModalOpen(true);
                        }}
                      >
                        Edit
                      </Button>
                      <Button
                        size="sm"
                        variant="danger"
                        icon={<Trash2 className="h-3.5 w-3.5" />}
                        onClick={() => setDeleteTarget({ type: 'org', id: o.id, label: o.name })}
                      >
                        Delete
                      </Button>
                    </>
                  )}
                </div>
              </div>
            ))}
          </div>
        </Panel>
      )}

      {/* Unit modal */}
      <Modal
        open={unitModalOpen}
        title={editingUnit ? 'Edit branch' : strings.organization.addBranchTitle}
        subtitle={strings.organization.addBranchSubtitle}
        onClose={() => setUnitModalOpen(false)}
        footer={
          <>
            <Button variant="secondary" onClick={() => setUnitModalOpen(false)}>
              {strings.common.cancel}
            </Button>
            <Button onClick={() => saveUnit.mutate()} loading={saveUnit.isPending}>
              {strings.organization.saveButton}
            </Button>
          </>
        }
      >
        <form
          onSubmit={(e: FormEvent) => {
            e.preventDefault();
            saveUnit.mutate();
          }}
          className="grid gap-3 sm:grid-cols-2"
        >
          <div className="sm:col-span-2">
            <Field label={strings.organization.parentLabel}>
              <SelectInput
                value={unitForm.parentId}
                onChange={(e) => setUnitForm({ ...unitForm, parentId: e.target.value })}
              >
                <option value="">{strings.organization.parentRootOption}</option>
                {(unitsQuery.data ?? [])
                  .filter((u) => u.id !== editingUnit?.id)
                  .map((u) => (
                    <option key={u.id} value={u.id}>
                      {u.name} ({u.code})
                    </option>
                  ))}
              </SelectInput>
            </Field>
          </div>
          <Field label={strings.organization.nameLabel} required>
            <TextInput
              required
              value={unitForm.name}
              onChange={(e) => setUnitForm({ ...unitForm, name: e.target.value })}
              placeholder={strings.organization.namePlaceholder}
            />
          </Field>
          <Field label={strings.organization.codeLabel} required>
            <TextInput
              required
              value={unitForm.code}
              onChange={(e) => setUnitForm({ ...unitForm, code: e.target.value })}
              placeholder={strings.organization.codePlaceholder}
            />
          </Field>
          <Field label={strings.organization.typeLabel}>
            <SelectInput
              value={unitForm.unitType}
              onChange={(e) => setUnitForm({ ...unitForm, unitType: e.target.value })}
            >
              <option value="HeadOffice">{enumLabels.unitType.HeadOffice}</option>
              <option value="Region">{enumLabels.unitType.Region}</option>
              <option value="Branch">{enumLabels.unitType.Branch}</option>
              <option value="Department">{enumLabels.unitType.Department}</option>
            </SelectInput>
          </Field>
          {editingUnit && (
            <label className="flex items-center gap-2 self-end pb-2 text-sm text-slate-700">
              <input
                type="checkbox"
                checked={unitForm.isActive}
                onChange={(e) => setUnitForm({ ...unitForm, isActive: e.target.checked })}
                className="h-4 w-4 rounded border-slate-300 text-teal-600"
              />
              Branch is active
            </label>
          )}
        </form>
      </Modal>

      {/* Location modal */}
      <Modal
        open={locationModalOpen}
        title={editingLocation ? 'Edit store room' : 'Add store room'}
        onClose={() => setLocationModalOpen(false)}
        footer={
          <>
            <Button variant="secondary" onClick={() => setLocationModalOpen(false)}>
              {strings.common.cancel}
            </Button>
            <Button onClick={() => saveLocation.mutate()} loading={saveLocation.isPending}>
              {strings.common.save}
            </Button>
          </>
        }
      >
        <div className="grid gap-3 sm:grid-cols-2">
          <Field label="Store room name" required>
            <TextInput
              value={locationForm.name}
              onChange={(e) => setLocationForm({ ...locationForm, name: e.target.value })}
            />
          </Field>
          <Field label="Belongs to branch" required>
            <SelectInput
              value={locationForm.orgUnitId}
              onChange={(e) => setLocationForm({ ...locationForm, orgUnitId: e.target.value })}
            >
              <option value="">Choose a branch</option>
              {(unitsQuery.data ?? []).map((u) => (
                <option key={u.id} value={u.id}>
                  {u.name} ({u.code})
                </option>
              ))}
            </SelectInput>
          </Field>
          <Field label="Place type">
            <SelectInput
              value={locationForm.locationType}
              onChange={(e) => setLocationForm({ ...locationForm, locationType: e.target.value })}
            >
              {Object.entries(enumLabels.locationType).map(([key, label]) => (
                <option key={key} value={key}>
                  {label}
                </option>
              ))}
            </SelectInput>
          </Field>
          <Field label="Address">
            <TextInput
              value={locationForm.address}
              onChange={(e) => setLocationForm({ ...locationForm, address: e.target.value })}
            />
          </Field>
          <label className="flex items-center gap-2 text-sm text-slate-700">
            <input
              type="checkbox"
              checked={locationForm.isStore}
              onChange={(e) => setLocationForm({ ...locationForm, isStore: e.target.checked })}
              className="h-4 w-4 rounded border-slate-300 text-teal-600"
            />
            This place holds stock
          </label>
          {editingLocation && (
            <label className="flex items-center gap-2 text-sm text-slate-700">
              <input
                type="checkbox"
                checked={locationForm.isActive}
                onChange={(e) => setLocationForm({ ...locationForm, isActive: e.target.checked })}
                className="h-4 w-4 rounded border-slate-300 text-teal-600"
              />
              Place is active
            </label>
          )}
        </div>
      </Modal>

      {/* User modal */}
      <Modal
        open={userModalOpen}
        title={editingUser ? 'Edit person' : 'Add person'}
        onClose={() => setUserModalOpen(false)}
        footer={
          <>
            <Button variant="secondary" onClick={() => setUserModalOpen(false)}>
              {strings.common.cancel}
            </Button>
            <Button onClick={() => saveUser.mutate()} loading={saveUser.isPending}>
              {editingUser ? strings.common.save : 'Add person'}
            </Button>
          </>
        }
      >
        <div className="grid gap-3 sm:grid-cols-2">
          <Field label="Full name" required>
            <TextInput
              value={userForm.fullName}
              onChange={(e) => setUserForm({ ...userForm, fullName: e.target.value })}
            />
          </Field>
          <Field label="Employee code" required>
            <TextInput
              value={userForm.employeeCode}
              onChange={(e) => setUserForm({ ...userForm, employeeCode: e.target.value })}
            />
          </Field>
          {!editingUser && (
            <>
              <Field label="Work email" required>
                <TextInput
                  type="email"
                  value={userForm.email}
                  onChange={(e) => setUserForm({ ...userForm, email: e.target.value })}
                />
              </Field>
              <Field label="Temporary password" required hint="At least 8 characters.">
                <TextInput
                  type="password"
                  value={userForm.password}
                  onChange={(e) => setUserForm({ ...userForm, password: e.target.value })}
                />
              </Field>
            </>
          )}
          <Field label="Home branch">
            <SelectInput
              value={userForm.orgUnitId}
              onChange={(e) => setUserForm({ ...userForm, orgUnitId: e.target.value })}
            >
              <option value="">No branch</option>
              {(unitsQuery.data ?? []).map((u) => (
                <option key={u.id} value={u.id}>
                  {u.name} ({u.code})
                </option>
              ))}
            </SelectInput>
          </Field>
          {!editingUser ? (
            <Field label="Role">
              <SelectInput
                value={userForm.roleName}
                onChange={(e) => setUserForm({ ...userForm, roleName: e.target.value })}
              >
                {ROLE_OPTIONS.map((role) => (
                  <option key={role} value={role}>
                    {role}
                  </option>
                ))}
              </SelectInput>
            </Field>
          ) : (
            <label className="flex items-center gap-2 self-end pb-2 text-sm text-slate-700">
              <input
                type="checkbox"
                checked={userForm.isActive}
                onChange={(e) => setUserForm({ ...userForm, isActive: e.target.checked })}
                className="h-4 w-4 rounded border-slate-300 text-teal-600"
              />
              Person can sign in
            </label>
          )}
          {editingUser && (
            <div className="sm:col-span-2 rounded-xl border border-slate-200 bg-slate-50/60 p-3">
              <div className="text-xs font-semibold uppercase tracking-wide text-slate-500">
                Roles at branches
              </div>
              <div className="mt-2 space-y-1.5">
                {(usersQuery.data?.find((u) => u.id === editingUser.id)?.unitRoles ?? editingUser.unitRoles).map((role) => (
                  <div
                    key={role.id}
                    className="flex items-center justify-between rounded-lg bg-white px-2.5 py-1.5 text-xs ring-1 ring-slate-200"
                  >
                    <span className="font-medium text-slate-700">
                      {unitMap.get(role.orgUnitId)?.name ?? `Unit #${role.orgUnitId}`} • {role.roleName}
                    </span>
                    <button
                      type="button"
                      onClick={() => revokeUnitRole.mutate(role.id)}
                      className="rounded p-1 text-slate-400 hover:bg-rose-50 hover:text-rose-700"
                      aria-label="Remove role"
                    >
                      <Trash2 className="h-3 w-3" />
                    </button>
                  </div>
                ))}
                {(usersQuery.data?.find((u) => u.id === editingUser.id)?.unitRoles ?? editingUser.unitRoles).length === 0 && (
                  <p className="text-xs text-slate-500">No extra branch roles yet.</p>
                )}
              </div>
              <div className="mt-2 flex flex-wrap items-end gap-2">
                <div className="min-w-40 flex-1">
                  <SelectInput
                    value={grantForm.orgUnitId}
                    onChange={(e) => setGrantForm({ ...grantForm, orgUnitId: e.target.value })}
                  >
                    <option value="">Choose a branch</option>
                    {(unitsQuery.data ?? []).map((u) => (
                      <option key={u.id} value={u.id}>
                        {u.name}
                      </option>
                    ))}
                  </SelectInput>
                </div>
                <div className="w-40">
                  <SelectInput
                    value={grantForm.roleName}
                    onChange={(e) => setGrantForm({ ...grantForm, roleName: e.target.value })}
                  >
                    {ROLE_OPTIONS.map((role) => (
                      <option key={role} value={role}>
                        {role}
                      </option>
                    ))}
                  </SelectInput>
                </div>
                <Button
                  size="sm"
                  variant="secondary"
                  onClick={() => grantUnitRole.mutate()}
                  loading={grantUnitRole.isPending}
                  disabled={!grantForm.orgUnitId}
                >
                  Grant role
                </Button>
              </div>
            </div>
          )}
        </div>
      </Modal>

      {/* Organization modal */}
      <Modal
        open={orgModalOpen}
        title={editingOrg ? 'Edit organization' : 'Add organization'}
        onClose={() => setOrgModalOpen(false)}
        footer={
          <>
            <Button variant="secondary" onClick={() => setOrgModalOpen(false)}>
              {strings.common.cancel}
            </Button>
            <Button onClick={() => saveOrg.mutate()} loading={saveOrg.isPending}>
              {editingOrg ? strings.common.save : 'Add organization'}
            </Button>
          </>
        }
      >
        <div className="grid gap-3">
          <Field label="Organization name" required>
            <TextInput
              value={orgForm.name}
              onChange={(e) => setOrgForm({ ...orgForm, name: e.target.value })}
            />
          </Field>
          {!editingOrg && (
            <Field label="Short slug" required hint="Used in links, for example nepal-horizon.">
              <TextInput
                value={orgForm.slug}
                onChange={(e) => setOrgForm({ ...orgForm, slug: e.target.value })}
              />
            </Field>
          )}
          {editingOrg && (
            <label className="flex items-center gap-2 text-sm text-slate-700">
              <input
                type="checkbox"
                checked={orgForm.isActive}
                onChange={(e) => setOrgForm({ ...orgForm, isActive: e.target.checked })}
                className="h-4 w-4 rounded border-slate-300 text-teal-600"
              />
              Organization is active
            </label>
          )}
        </div>
      </Modal>

      <ConfirmDialog
        open={deleteTarget !== null}
        title={strings.common.confirmDeleteTitle}
        message={`${strings.common.confirmDeleteMessage}${deleteTarget ? ` (${deleteTarget.label})` : ''}`}
        busy={deleteRecord.isPending}
        onCancel={() => setDeleteTarget(null)}
        onConfirm={() => deleteTarget && deleteRecord.mutate(deleteTarget)}
      />
    </div>
  );
}
