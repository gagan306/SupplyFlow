import { useMemo, useState, type FormEvent } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { PackagePlus, Pencil, Plus, Trash2 } from 'lucide-react';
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
  Tabs,
  TextAreaInput,
  TextInput,
  statusToneFor,
} from '@/shared/ui/UiPrimitives';
import { enumLabels, mapLabel, strings } from '@/content/strings';

interface CatalogItem {
  id: number;
  categoryId: number;
  uomId: number;
  name: string;
  sku: string;
  description: string;
  itemKind: string;
  reorderLevel: number;
  isActive: boolean;
}

interface CategoryItem {
  id: number;
  parentId: number | null;
  name: string;
}

interface UomItem {
  id: number;
  name: string;
  symbol: string;
}

interface SupplierItem {
  id: number;
  name: string;
  contactName: string;
  phone: string;
  email: string;
  address: string;
  isActive: boolean;
}

interface DeleteTarget {
  type: 'item' | 'category' | 'uom' | 'supplier';
  id: number;
  label: string;
}

const emptyItemForm = {
  name: '',
  sku: '',
  description: '',
  categoryId: '',
  uomId: '',
  itemKind: 'Consumable',
  reorderLevel: '0',
};

const emptySupplierForm = {
  name: '',
  contactName: '',
  phone: '',
  email: '',
  address: '',
  isActive: true,
};

export default function CatalogPage() {
  const { hasPermission } = useAuth();
  const qc = useQueryClient();
  const canManage = hasPermission('Catalog.Manage');

  const [activeTab, setActiveTab] = useState('items');
  const [kindFilter, setKindFilter] = useState<'ALL' | 'Consumable' | 'Reusable'>('ALL');
  const [search, setSearch] = useState('');
  const [actionError, setActionError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);

  const [itemModalOpen, setItemModalOpen] = useState(false);
  const [editingItem, setEditingItem] = useState<CatalogItem | null>(null);
  const [itemForm, setItemForm] = useState(emptyItemForm);

  const [categoryForm, setCategoryForm] = useState({ name: '', parentId: '' });
  const [editingCategoryId, setEditingCategoryId] = useState<number | null>(null);
  const [uomForm, setUomForm] = useState({ name: '', symbol: '' });
  const [editingUomId, setEditingUomId] = useState<number | null>(null);

  const [supplierModalOpen, setSupplierModalOpen] = useState(false);
  const [editingSupplier, setEditingSupplier] = useState<SupplierItem | null>(null);
  const [supplierForm, setSupplierForm] = useState(emptySupplierForm);

  const [deleteTarget, setDeleteTarget] = useState<DeleteTarget | null>(null);

  const itemsQuery = useQuery({
    queryKey: ['catalog-items'],
    queryFn: () => apiRequest<CatalogItem[]>('/api/v1/catalog/items?includeInactive=true'),
  });
  const categoriesQuery = useQuery({
    queryKey: ['catalog-categories'],
    queryFn: () => apiRequest<CategoryItem[]>('/api/v1/catalog/categories'),
  });
  const uomsQuery = useQuery({
    queryKey: ['catalog-uoms'],
    queryFn: () => apiRequest<UomItem[]>('/api/v1/catalog/uoms'),
  });
  const suppliersQuery = useQuery({
    queryKey: ['catalog-suppliers'],
    queryFn: () => apiRequest<SupplierItem[]>('/api/v1/catalog/suppliers'),
  });

  const invalidateCatalog = () => {
    void qc.invalidateQueries({ queryKey: ['catalog-items'] });
    void qc.invalidateQueries({ queryKey: ['catalog-categories'] });
    void qc.invalidateQueries({ queryKey: ['catalog-uoms'] });
    void qc.invalidateQueries({ queryKey: ['catalog-suppliers'] });
    void qc.invalidateQueries({ queryKey: ['dashboard-summary'] });
  };

  const onMutationError = (err: unknown) => {
    setNotice(null);
    setActionError(err instanceof Error ? err.message : strings.common.genericError);
  };

  const saveItem = useMutation({
    mutationFn: () => {
      const payload = {
        categoryId: Number(itemForm.categoryId),
        uomId: Number(itemForm.uomId),
        name: itemForm.name,
        sku: itemForm.sku,
        description: itemForm.description,
        itemKind: itemForm.itemKind,
        reorderLevel: Number(itemForm.reorderLevel) || 0,
      };
      return editingItem
        ? apiRequest<CatalogItem>(`/api/v1/catalog/items/${editingItem.id}`, {
            method: 'PUT',
            body: JSON.stringify({ ...payload, imageUrl: null, isActive: editingItem.isActive }),
          })
        : apiRequest<CatalogItem>('/api/v1/catalog/items', {
            method: 'POST',
            body: JSON.stringify(payload),
          });
    },
    onSuccess: () => {
      setItemModalOpen(false);
      setEditingItem(null);
      setItemForm(emptyItemForm);
      setActionError(null);
      setNotice(editingItem ? 'Item updated.' : 'Item added.');
      invalidateCatalog();
    },
    onError: onMutationError,
  });

  const saveCategory = useMutation({
    mutationFn: () => {
      const payload = {
        name: categoryForm.name,
        parentId: categoryForm.parentId ? Number(categoryForm.parentId) : null,
      };
      return editingCategoryId
        ? apiRequest(`/api/v1/catalog/categories/${editingCategoryId}`, {
            method: 'PUT',
            body: JSON.stringify(payload),
          })
        : apiRequest('/api/v1/catalog/categories', {
            method: 'POST',
            body: JSON.stringify(payload),
          });
    },
    onSuccess: () => {
      setCategoryForm({ name: '', parentId: '' });
      setEditingCategoryId(null);
      setActionError(null);
      invalidateCatalog();
    },
    onError: onMutationError,
  });

  const saveUom = useMutation({
    mutationFn: () => {
      const payload = { name: uomForm.name, symbol: uomForm.symbol };
      return editingUomId
        ? apiRequest(`/api/v1/catalog/uoms/${editingUomId}`, {
            method: 'PUT',
            body: JSON.stringify(payload),
          })
        : apiRequest('/api/v1/catalog/uoms', {
            method: 'POST',
            body: JSON.stringify(payload),
          });
    },
    onSuccess: () => {
      setUomForm({ name: '', symbol: '' });
      setEditingUomId(null);
      setActionError(null);
      invalidateCatalog();
    },
    onError: onMutationError,
  });

  const saveSupplier = useMutation({
    mutationFn: () =>
      editingSupplier
        ? apiRequest(`/api/v1/catalog/suppliers/${editingSupplier.id}`, {
            method: 'PUT',
            body: JSON.stringify(supplierForm),
          })
        : apiRequest('/api/v1/catalog/suppliers', {
            method: 'POST',
            body: JSON.stringify(supplierForm),
          }),
    onSuccess: () => {
      setSupplierModalOpen(false);
      setEditingSupplier(null);
      setSupplierForm(emptySupplierForm);
      setActionError(null);
      invalidateCatalog();
    },
    onError: onMutationError,
  });

  const deleteRecord = useMutation({
    mutationFn: (target: DeleteTarget) => {
      const paths = {
        item: `/api/v1/catalog/items/${target.id}`,
        category: `/api/v1/catalog/categories/${target.id}`,
        uom: `/api/v1/catalog/uoms/${target.id}`,
        supplier: `/api/v1/catalog/suppliers/${target.id}`,
      };
      return apiRequest<void>(paths[target.type], { method: 'DELETE' });
    },
    onSuccess: () => {
      setDeleteTarget(null);
      setActionError(null);
      setNotice('Record deleted.');
      invalidateCatalog();
    },
    onError: (err) => {
      setDeleteTarget(null);
      onMutationError(err);
    },
  });

  const filteredItems = useMemo(() => {
    const term = search.trim().toLowerCase();
    return (itemsQuery.data ?? []).filter((item) => {
      const matchesKind = kindFilter === 'ALL' || item.itemKind === kindFilter;
      const matchesSearch =
        !term ||
        item.name.toLowerCase().includes(term) ||
        item.sku.toLowerCase().includes(term) ||
        item.description.toLowerCase().includes(term);
      return matchesKind && matchesSearch;
    });
  }, [itemsQuery.data, kindFilter, search]);

  if (itemsQuery.isLoading) return <LoadingState />;
  if (itemsQuery.error) return <ErrorBanner message={strings.catalog.loadError} />;

  const categoryMap = new Map((categoriesQuery.data ?? []).map((c) => [c.id, c.name]));
  const uomMap = new Map((uomsQuery.data ?? []).map((u) => [u.id, u]));

  function openCreateItem() {
    setEditingItem(null);
    setItemForm({
      ...emptyItemForm,
      categoryId: String(categoriesQuery.data?.[0]?.id ?? ''),
      uomId: String(uomsQuery.data?.[0]?.id ?? ''),
    });
    setItemModalOpen(true);
  }

  function openEditItem(item: CatalogItem) {
    setEditingItem(item);
    setItemForm({
      name: item.name,
      sku: item.sku,
      description: item.description,
      categoryId: String(item.categoryId),
      uomId: String(item.uomId),
      itemKind: item.itemKind,
      reorderLevel: String(item.reorderLevel),
    });
    setItemModalOpen(true);
  }

  function submitItem(e: FormEvent) {
    e.preventDefault();
    saveItem.mutate();
  }

  function openCreateSupplier() {
    setEditingSupplier(null);
    setSupplierForm(emptySupplierForm);
    setSupplierModalOpen(true);
  }

  function openEditSupplier(supplier: SupplierItem) {
    setEditingSupplier(supplier);
    setSupplierForm({
      name: supplier.name,
      contactName: supplier.contactName,
      phone: supplier.phone,
      email: supplier.email,
      address: supplier.address,
      isActive: supplier.isActive,
    });
    setSupplierModalOpen(true);
  }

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
          canManage && (
            <Button icon={<PackagePlus className="h-4 w-4" />} onClick={openCreateItem}>
              Add item
            </Button>
          )
        }
      />

      {actionError && <ErrorBanner message={actionError} />}
      {notice && <Notice tone="success" onDismiss={() => setNotice(null)}>{notice}</Notice>}

      <Tabs
        active={activeTab}
        onChange={setActiveTab}
        tabs={[
          { id: 'items', label: 'Items', count: itemsQuery.data?.length },
          { id: 'setup', label: 'Categories & units', count: (categoriesQuery.data?.length ?? 0) + (uomsQuery.data?.length ?? 0) },
          { id: 'suppliers', label: 'Suppliers', count: suppliersQuery.data?.length },
        ]}
      />

      {activeTab === 'items' && (
        <Panel
          title={strings.catalog.itemsTitle}
          right={
            <div className="flex flex-wrap items-center gap-2">
              <div className="w-44">
                <SearchInput value={search} onChange={setSearch} placeholder="Search items..." />
              </div>
              <div className="inline-flex rounded-lg border border-slate-200 bg-white p-1">
                {(['ALL', 'Consumable', 'Reusable'] as const).map((k) => (
                  <button
                    key={k}
                    type="button"
                    onClick={() => setKindFilter(k)}
                    className={`rounded-md px-3 py-1 text-xs font-semibold transition ${
                      kindFilter === k ? 'bg-slate-900 text-white' : 'text-slate-600 hover:text-slate-900'
                    }`}
                  >
                    {filterLabels[k]}
                  </button>
                ))}
              </div>
            </div>
          }
        >
          {filteredItems.length === 0 ? (
            <EmptyState title={strings.catalog.emptyItems} icon={<PackagePlus className="h-6 w-6" />} />
          ) : (
            <div className="overflow-x-auto">
              <table className="w-full text-left text-sm">
                <thead>
                  <tr className="border-b border-slate-200 text-xs text-slate-500">
                    <th className="pb-2.5 font-semibold">{strings.catalog.colCode}</th>
                    <th className="pb-2.5 font-semibold">{strings.catalog.colName}</th>
                    <th className="pb-2.5 font-semibold">{strings.catalog.colType}</th>
                    <th className="pb-2.5 font-semibold">Category</th>
                    <th className="pb-2.5 text-right font-semibold">{strings.catalog.colWarnBelow}</th>
                    {canManage && <th className="pb-2.5 text-right font-semibold">Actions</th>}
                  </tr>
                </thead>
                <tbody className="divide-y divide-slate-100">
                  {filteredItems.map((item) => (
                    <tr key={item.id} className={`hover:bg-slate-50/80 ${item.isActive ? '' : 'opacity-60'}`}>
                      <td className="py-3 font-mono text-xs font-semibold text-teal-700">{item.sku}</td>
                      <td className="py-3">
                        <div className="flex items-center gap-2 font-semibold text-slate-900">
                          {item.name}
                          {!item.isActive && <StatusBadge label={strings.common.inactive} tone="slate" />}
                        </div>
                        <div className="text-xs text-slate-500">{item.description}</div>
                      </td>
                      <td className="py-3">
                        <StatusBadge
                          label={mapLabel(enumLabels.itemKind, item.itemKind)}
                          tone={statusToneFor(item.itemKind)}
                        />
                      </td>
                      <td className="py-3 text-xs text-slate-600">
                        {categoryMap.get(item.categoryId) ?? strings.common.noneDash}
                      </td>
                      <td className="py-3 text-right font-mono text-xs tabular-nums text-slate-700">
                        {item.reorderLevel} {uomMap.get(item.uomId)?.symbol ?? ''}
                      </td>
                      {canManage && (
                        <td className="py-3">
                          <div className="flex justify-end gap-1">
                            <button
                              type="button"
                              onClick={() => openEditItem(item)}
                              className="rounded-lg p-1.5 text-slate-500 transition hover:bg-teal-50 hover:text-teal-700"
                              aria-label={`Edit ${item.name}`}
                            >
                              <Pencil className="h-3.5 w-3.5" />
                            </button>
                            <button
                              type="button"
                              onClick={() => setDeleteTarget({ type: 'item', id: item.id, label: item.name })}
                              className="rounded-lg p-1.5 text-slate-500 transition hover:bg-rose-50 hover:text-rose-700"
                              aria-label={`Delete ${item.name}`}
                            >
                              <Trash2 className="h-3.5 w-3.5" />
                            </button>
                          </div>
                        </td>
                      )}
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </Panel>
      )}

      {activeTab === 'setup' && (
        <div className="grid gap-6 lg:grid-cols-2">
          <Panel title="Categories" subtitle="Group items so people find them faster.">
            {canManage && (
              <form
                onSubmit={(e) => {
                  e.preventDefault();
                  saveCategory.mutate();
                }}
                className="mb-4 space-y-2 rounded-xl border border-slate-200 bg-slate-50/60 p-3"
              >
                <div className="grid gap-2 sm:grid-cols-2">
                  <TextInput
                    required
                    placeholder="Category name"
                    value={categoryForm.name}
                    onChange={(e) => setCategoryForm({ ...categoryForm, name: e.target.value })}
                  />
                  <SelectInput
                    value={categoryForm.parentId}
                    onChange={(e) => setCategoryForm({ ...categoryForm, parentId: e.target.value })}
                  >
                    <option value="">No parent</option>
                    {(categoriesQuery.data ?? []).map((c) => (
                      <option key={c.id} value={c.id}>
                        {c.name}
                      </option>
                    ))}
                  </SelectInput>
                </div>
                <div className="flex gap-2">
                  <Button type="submit" size="sm" loading={saveCategory.isPending} icon={<Plus className="h-3.5 w-3.5" />}>
                    {editingCategoryId ? 'Save category' : 'Add category'}
                  </Button>
                  {editingCategoryId && (
                    <Button
                      type="button"
                      size="sm"
                      variant="secondary"
                      onClick={() => {
                        setEditingCategoryId(null);
                        setCategoryForm({ name: '', parentId: '' });
                      }}
                    >
                      Cancel
                    </Button>
                  )}
                </div>
              </form>
            )}
            <div className="divide-y divide-slate-100">
              {(categoriesQuery.data ?? []).map((c) => (
                <div key={c.id} className="flex items-center justify-between py-2.5 first:pt-0 last:pb-0">
                  <div>
                    <div className="text-sm font-semibold text-slate-900">{c.name}</div>
                    <div className="text-xs text-slate-500">
                      {c.parentId ? `Under ${categoryMap.get(c.parentId) ?? 'another category'}` : 'Top-level category'}
                    </div>
                  </div>
                  {canManage && (
                    <div className="flex gap-1">
                      <button
                        type="button"
                        onClick={() => {
                          setEditingCategoryId(c.id);
                          setCategoryForm({ name: c.name, parentId: c.parentId ? String(c.parentId) : '' });
                        }}
                        className="rounded-lg p-1.5 text-slate-500 hover:bg-teal-50 hover:text-teal-700"
                        aria-label="Edit category"
                      >
                        <Pencil className="h-3.5 w-3.5" />
                      </button>
                      <button
                        type="button"
                        onClick={() => setDeleteTarget({ type: 'category', id: c.id, label: c.name })}
                        className="rounded-lg p-1.5 text-slate-500 hover:bg-rose-50 hover:text-rose-700"
                        aria-label="Delete category"
                      >
                        <Trash2 className="h-3.5 w-3.5" />
                      </button>
                    </div>
                  )}
                </div>
              ))}
              {(categoriesQuery.data ?? []).length === 0 && (
                <p className="py-4 text-center text-xs text-slate-500">No categories yet.</p>
              )}
            </div>
          </Panel>

          <Panel title="Units of measure" subtitle="How amounts are counted (piece, box, ream...).">
            {canManage && (
              <form
                onSubmit={(e) => {
                  e.preventDefault();
                  saveUom.mutate();
                }}
                className="mb-4 space-y-2 rounded-xl border border-slate-200 bg-slate-50/60 p-3"
              >
                <div className="grid gap-2 sm:grid-cols-2">
                  <TextInput
                    required
                    placeholder="Unit name (e.g. Box)"
                    value={uomForm.name}
                    onChange={(e) => setUomForm({ ...uomForm, name: e.target.value })}
                  />
                  <TextInput
                    required
                    placeholder="Short symbol (e.g. BOX)"
                    value={uomForm.symbol}
                    onChange={(e) => setUomForm({ ...uomForm, symbol: e.target.value })}
                  />
                </div>
                <div className="flex gap-2">
                  <Button type="submit" size="sm" loading={saveUom.isPending} icon={<Plus className="h-3.5 w-3.5" />}>
                    {editingUomId ? 'Save unit' : 'Add unit'}
                  </Button>
                  {editingUomId && (
                    <Button
                      type="button"
                      size="sm"
                      variant="secondary"
                      onClick={() => {
                        setEditingUomId(null);
                        setUomForm({ name: '', symbol: '' });
                      }}
                    >
                      Cancel
                    </Button>
                  )}
                </div>
              </form>
            )}
            <div className="divide-y divide-slate-100">
              {(uomsQuery.data ?? []).map((u) => (
                <div key={u.id} className="flex items-center justify-between py-2.5 first:pt-0 last:pb-0">
                  <div className="flex items-center gap-2">
                    <StatusBadge label={u.symbol} tone="teal" />
                    <span className="text-sm font-semibold text-slate-800">{u.name}</span>
                  </div>
                  {canManage && (
                    <div className="flex gap-1">
                      <button
                        type="button"
                        onClick={() => {
                          setEditingUomId(u.id);
                          setUomForm({ name: u.name, symbol: u.symbol });
                        }}
                        className="rounded-lg p-1.5 text-slate-500 hover:bg-teal-50 hover:text-teal-700"
                        aria-label="Edit unit"
                      >
                        <Pencil className="h-3.5 w-3.5" />
                      </button>
                      <button
                        type="button"
                        onClick={() => setDeleteTarget({ type: 'uom', id: u.id, label: u.name })}
                        className="rounded-lg p-1.5 text-slate-500 hover:bg-rose-50 hover:text-rose-700"
                        aria-label="Delete unit"
                      >
                        <Trash2 className="h-3.5 w-3.5" />
                      </button>
                    </div>
                  )}
                </div>
              ))}
              {(uomsQuery.data ?? []).length === 0 && (
                <p className="py-4 text-center text-xs text-slate-500">No units yet.</p>
              )}
            </div>
          </Panel>
        </div>
      )}

      {activeTab === 'suppliers' && (
        <Panel
          title={strings.catalog.suppliersTitle}
          subtitle={strings.catalog.suppliersSubtitle}
          right={
            canManage && (
              <Button size="sm" icon={<Plus className="h-3.5 w-3.5" />} onClick={openCreateSupplier}>
                Add supplier
              </Button>
            )
          }
        >
          {(suppliersQuery.data ?? []).length === 0 ? (
            <EmptyState title={strings.catalog.emptySuppliers} />
          ) : (
            <div className="grid gap-3 sm:grid-cols-2 xl:grid-cols-3">
              {(suppliersQuery.data ?? []).map((s) => (
                <div key={s.id} className={`rounded-xl border border-slate-200 p-4 ${s.isActive ? '' : 'opacity-60'}`}>
                  <div className="flex items-start justify-between gap-2">
                    <div className="text-sm font-bold text-slate-900">{s.name}</div>
                    {canManage && (
                      <div className="flex gap-1">
                        <button
                          type="button"
                          onClick={() => openEditSupplier(s)}
                          className="rounded-lg p-1.5 text-slate-500 hover:bg-teal-50 hover:text-teal-700"
                          aria-label="Edit supplier"
                        >
                          <Pencil className="h-3.5 w-3.5" />
                        </button>
                        <button
                          type="button"
                          onClick={() => setDeleteTarget({ type: 'supplier', id: s.id, label: s.name })}
                          className="rounded-lg p-1.5 text-slate-500 hover:bg-rose-50 hover:text-rose-700"
                          aria-label="Delete supplier"
                        >
                          <Trash2 className="h-3.5 w-3.5" />
                        </button>
                      </div>
                    )}
                  </div>
                  <div className="mt-1 text-xs text-slate-600">
                    {s.contactName || 'No contact'} • {s.phone || 'No phone'}
                  </div>
                  <div className="text-xs text-slate-500">{s.email || 'No email'}</div>
                  <div className="mt-1 text-xs text-slate-500">{s.address}</div>
                </div>
              ))}
            </div>
          )}
        </Panel>
      )}

      <Modal
        open={itemModalOpen}
        title={editingItem ? 'Edit item' : 'Add item'}
        subtitle="Items are the things your branches stock or lend out."
        onClose={() => setItemModalOpen(false)}
        footer={
          <>
            <Button variant="secondary" onClick={() => setItemModalOpen(false)}>
              {strings.common.cancel}
            </Button>
            <Button onClick={() => saveItem.mutate()} loading={saveItem.isPending}>
              {editingItem ? strings.common.save : 'Add item'}
            </Button>
          </>
        }
      >
        <form onSubmit={submitItem} className="grid gap-3 sm:grid-cols-2">
          <Field label="Item name" required>
            <TextInput
              required
              value={itemForm.name}
              onChange={(e) => setItemForm({ ...itemForm, name: e.target.value })}
              placeholder="A4 Copier Paper 80gsm"
            />
          </Field>
          <Field label="Item code (SKU)" required>
            <TextInput
              required
              value={itemForm.sku}
              onChange={(e) => setItemForm({ ...itemForm, sku: e.target.value })}
              placeholder="CON-PAP-A4"
            />
          </Field>
          <Field label="Category" required>
            <SelectInput
              required
              value={itemForm.categoryId}
              onChange={(e) => setItemForm({ ...itemForm, categoryId: e.target.value })}
            >
              <option value="">Choose a category</option>
              {(categoriesQuery.data ?? []).map((c) => (
                <option key={c.id} value={c.id}>
                  {c.name}
                </option>
              ))}
            </SelectInput>
          </Field>
          <Field label="Unit of measure" required>
            <SelectInput
              required
              value={itemForm.uomId}
              onChange={(e) => setItemForm({ ...itemForm, uomId: e.target.value })}
            >
              <option value="">Choose a unit</option>
              {(uomsQuery.data ?? []).map((u) => (
                <option key={u.id} value={u.id}>
                  {u.name} ({u.symbol})
                </option>
              ))}
            </SelectInput>
          </Field>
          <Field label="Item type">
            <SelectInput
              value={itemForm.itemKind}
              onChange={(e) => setItemForm({ ...itemForm, itemKind: e.target.value })}
            >
              <option value="Consumable">{enumLabels.itemKind.Consumable}</option>
              <option value="Reusable">{enumLabels.itemKind.Reusable}</option>
            </SelectInput>
          </Field>
          <Field label="Warn when stock is below">
            <TextInput
              type="number"
              min="0"
              step="0.01"
              value={itemForm.reorderLevel}
              onChange={(e) => setItemForm({ ...itemForm, reorderLevel: e.target.value })}
            />
          </Field>
          <div className="sm:col-span-2">
            <Field label="Description">
              <TextAreaInput
                rows={3}
                value={itemForm.description}
                onChange={(e) => setItemForm({ ...itemForm, description: e.target.value })}
                placeholder="What this item is used for..."
              />
            </Field>
          </div>
        </form>
      </Modal>

      <Modal
        open={supplierModalOpen}
        title={editingSupplier ? 'Edit supplier' : 'Add supplier'}
        onClose={() => setSupplierModalOpen(false)}
        footer={
          <>
            <Button variant="secondary" onClick={() => setSupplierModalOpen(false)}>
              {strings.common.cancel}
            </Button>
            <Button onClick={() => saveSupplier.mutate()} loading={saveSupplier.isPending}>
              {editingSupplier ? strings.common.save : 'Add supplier'}
            </Button>
          </>
        }
      >
        <div className="grid gap-3 sm:grid-cols-2">
          <Field label="Supplier name" required>
            <TextInput
              value={supplierForm.name}
              onChange={(e) => setSupplierForm({ ...supplierForm, name: e.target.value })}
            />
          </Field>
          <Field label="Contact person">
            <TextInput
              value={supplierForm.contactName}
              onChange={(e) => setSupplierForm({ ...supplierForm, contactName: e.target.value })}
            />
          </Field>
          <Field label="Phone">
            <TextInput
              value={supplierForm.phone}
              onChange={(e) => setSupplierForm({ ...supplierForm, phone: e.target.value })}
            />
          </Field>
          <Field label="Email">
            <TextInput
              type="email"
              value={supplierForm.email}
              onChange={(e) => setSupplierForm({ ...supplierForm, email: e.target.value })}
            />
          </Field>
          <div className="sm:col-span-2">
            <Field label="Address">
              <TextInput
                value={supplierForm.address}
                onChange={(e) => setSupplierForm({ ...supplierForm, address: e.target.value })}
              />
            </Field>
          </div>
          <label className="flex items-center gap-2 text-sm text-slate-700">
            <input
              type="checkbox"
              checked={supplierForm.isActive}
              onChange={(e) => setSupplierForm({ ...supplierForm, isActive: e.target.checked })}
              className="h-4 w-4 rounded border-slate-300 text-teal-600"
            />
            Supplier is active
          </label>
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
