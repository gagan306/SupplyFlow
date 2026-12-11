import { Fragment, useState } from 'react';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { FileDown, FileSpreadsheet, RefreshCw, Upload } from 'lucide-react';
import { apiDownload, apiRequest, apiUpload } from '@/shared/api/httpClient';
import { useAuth } from '@/shared/auth/AuthContext';
import {
  Button,
  EmptyState,
  ErrorBanner,
  LoadingState,
  ModuleHeader,
  Notice,
  Panel,
  SearchInput,
  SelectInput,
  StatusBadge,
} from '@/shared/ui/UiPrimitives';
import { enumLabels, formatShortDate, mapLabel, strings } from '@/content/strings';

interface AuditRow {
  id: number;
  organizationId: number | null;
  action: string;
  entityType: string;
  entityId: string;
  oldValues: string | null;
  newValues: string | null;
  createdBy: string;
  createdAt: string;
}

const subjectLabels: Record<string, string> = {
  AppUser: 'User account',
  Organization: 'Organization',
  OrgUnit: 'Branch or department',
  Location: 'Store room or place',
  Item: 'Supply item',
  Category: 'Item category',
  UnitOfMeasure: 'Unit of measure',
  Supplier: 'Supplier',
  BarcodeRecord: 'Label',
  LabelBatch: 'Label batch',
  StockBalance: 'Stock balance',
  GoodsReceipt: 'Delivery',
  Asset: 'Equipment',
  Loan: 'Borrowed item',
  SupplyRequest: 'Request for items',
  Shipment: 'Shipment',
  UserUnitRole: 'Person role',
};

export default function AuditPage() {
  const qc = useQueryClient();
  const { hasPermission } = useAuth();
  const [search, setSearch] = useState('');
  const [limit, setLimit] = useState('50');
  const [expandedId, setExpandedId] = useState<number | null>(null);
  const [reportError, setReportError] = useState<string | null>(null);
  const [reportNotice, setReportNotice] = useState<string | null>(null);

  const logsQuery = useQuery({
    queryKey: ['audit-logs', limit],
    queryFn: () => apiRequest<AuditRow[]>(`/api/v1/audit/logs?limit=${limit}`),
  });

  async function downloadReport(path: string, filename: string) {
    setReportError(null);
    try {
      await apiDownload(path, filename);
    } catch (err) {
      setReportError(err instanceof Error ? err.message : strings.common.genericError);
    }
  }

  async function importFile(path: string, file: File) {
    setReportError(null);
    setReportNotice(null);
    try {
      const result = await apiUpload<{ imported: number; skipped?: number; errors: string[] }>(path, file);
      setReportNotice(
        `Imported ${result.imported} row(s)${result.skipped ? `, skipped ${result.skipped}` : ''}.` +
          (result.errors.length ? ` First issue: ${result.errors[0]}` : '')
      );
      void qc.invalidateQueries();
    } catch (err) {
      setReportError(err instanceof Error ? err.message : strings.common.genericError);
    }
  }

  if (logsQuery.isLoading) return <LoadingState />;
  if (logsQuery.error) return <ErrorBanner message={strings.audit.loadError} />;

  const term = search.trim().toLowerCase();
  const filteredLogs = (logsQuery.data ?? []).filter((log) => {
    if (!term) return true;
    return (
      log.action.toLowerCase().includes(term) ||
      log.entityType.toLowerCase().includes(term) ||
      log.createdBy.toLowerCase().includes(term) ||
      (log.newValues ?? '').toLowerCase().includes(term)
    );
  });

  return (
    <div className="space-y-6">
      <ModuleHeader
        eyebrow={strings.audit.eyebrow}
        title={strings.audit.title}
        description={strings.audit.description}
        actions={
          <Button
            size="sm"
            variant="secondary"
            icon={<RefreshCw className="h-3.5 w-3.5" />}
            onClick={() => void qc.invalidateQueries({ queryKey: ['audit-logs'] })}
          >
            {strings.common.refresh}
          </Button>
        }
      />

      {hasPermission('Audit.Read') && (
        <Panel
          title="Reports & exports"
          subtitle="Download operational reports or import data from Excel."
        >
          <div className="flex flex-wrap gap-2">
            <Button size="sm" variant="secondary" icon={<FileSpreadsheet className="h-3.5 w-3.5" />}
              onClick={() => void downloadReport('/api/v1/reports/stock-by-branch?format=excel', 'stock-by-branch.xlsx')}>
              Stock by branch
            </Button>
            <Button size="sm" variant="secondary" icon={<FileSpreadsheet className="h-3.5 w-3.5" />}
              onClick={() => void downloadReport('/api/v1/reports/overdue-loans?format=excel', 'overdue-loans.xlsx')}>
              Overdue loans
            </Button>
            <Button size="sm" variant="secondary" icon={<FileSpreadsheet className="h-3.5 w-3.5" />}
              onClick={() => void downloadReport('/api/v1/reports/usage-by-department?format=excel', 'usage-by-department.xlsx')}>
              Usage by department
            </Button>
            <Button size="sm" variant="ghost" icon={<FileDown className="h-3.5 w-3.5" />}
              onClick={() => void downloadReport('/api/v1/reports/stock-by-branch?format=pdf', 'stock-by-branch.pdf')}>
              Stock by branch (PDF)
            </Button>
            <Button size="sm" variant="ghost" icon={<FileDown className="h-3.5 w-3.5" />}
              onClick={() => void downloadReport('/api/v1/reports/overdue-loans?format=pdf', 'overdue-loans.pdf')}>
              Overdue loans (PDF)
            </Button>
            <Button size="sm" variant="ghost" icon={<FileDown className="h-3.5 w-3.5" />}
              onClick={() => void downloadReport('/api/v1/reports/items/export?format=excel', 'items.xlsx')}>
              Items template
            </Button>
          </div>

          {(hasPermission('Catalog.Manage') || hasPermission('Stock.Write')) && (
            <div className="mt-4 flex flex-wrap gap-2 border-t border-slate-100 pt-4">
              {hasPermission('Catalog.Manage') && (
                <label className="inline-flex cursor-pointer items-center gap-1.5 rounded-lg border border-slate-300 bg-white px-3 py-1.5 text-xs font-semibold text-slate-700 transition hover:border-teal-500 hover:text-teal-800">
                  <Upload className="h-3.5 w-3.5" />
                  Import items (Excel)
                  <input type="file" accept=".xlsx" className="hidden"
                    onChange={(e) => { const f = e.target.files?.[0]; if (f) void importFile('/api/v1/reports/items/import', f); e.target.value = ''; }} />
                </label>
              )}
              {hasPermission('Stock.Write') && (
                <label className="inline-flex cursor-pointer items-center gap-1.5 rounded-lg border border-slate-300 bg-white px-3 py-1.5 text-xs font-semibold text-slate-700 transition hover:border-teal-500 hover:text-teal-800">
                  <Upload className="h-3.5 w-3.5" />
                  Import opening stock (Excel)
                  <input type="file" accept=".xlsx" className="hidden"
                    onChange={(e) => { const f = e.target.files?.[0]; if (f) void importFile('/api/v1/reports/opening-stock/import', f); e.target.value = ''; }} />
                </label>
              )}
              {hasPermission('Stock.Read') && (
                <Button size="sm" variant="ghost" icon={<FileDown className="h-3.5 w-3.5" />}
                  onClick={() => void downloadReport('/api/v1/reports/opening-stock/export?format=excel', 'opening-stock.xlsx')}>
                  Opening stock template
                </Button>
              )}
            </div>
          )}

          {reportError && <div className="mt-3"><ErrorBanner message={reportError} /></div>}
          {reportNotice && (
            <div className="mt-3">
              <Notice tone="success" onDismiss={() => setReportNotice(null)}>{reportNotice}</Notice>
            </div>
          )}
        </Panel>
      )}

      <Panel
        title={strings.audit.listTitle}
        subtitle="Activity is kept forever and cannot be edited or deleted."
        right={
          <div className="flex flex-wrap items-center gap-2">
            <div className="w-52">
              <SearchInput value={search} onChange={setSearch} placeholder="Search activity..." />
            </div>
            <SelectInput value={limit} onChange={(e) => setLimit(e.target.value)} className="w-28">
              <option value="50">Last 50</option>
              <option value="100">Last 100</option>
              <option value="200">Last 200</option>
            </SelectInput>
          </div>
        }
      >
        {filteredLogs.length === 0 ? (
          <EmptyState title={strings.audit.emptyAudit} description="Actions such as signing in, approving requests, or moving stock will appear here." />
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full text-left text-sm">
              <thead>
                <tr className="border-b border-slate-200 text-xs text-slate-500">
                  <th className="pb-2.5 font-semibold">{strings.audit.colWhen}</th>
                  <th className="pb-2.5 font-semibold">{strings.audit.colWhat}</th>
                  <th className="pb-2.5 font-semibold">{strings.audit.colAbout}</th>
                  <th className="pb-2.5 font-semibold">{strings.audit.colWho}</th>
                  <th className="pb-2.5 font-semibold">{strings.audit.colDetails}</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-100">
                {filteredLogs.map((log) => (
                  <Fragment key={log.id}>
                    <tr
                      onClick={() => setExpandedId(expandedId === log.id ? null : log.id)}
                      className="cursor-pointer hover:bg-slate-50/80"
                    >
                      <td className="py-2.5 font-mono text-xs text-slate-500">
                        {formatShortDate(log.createdAt)}
                      </td>
                      <td className="py-2.5">
                        <StatusBadge
                          label={mapLabel(enumLabels.auditAction, log.action, log.action)}
                          tone="indigo"
                        />
                      </td>
                      <td className="py-2.5 text-xs text-slate-700">
                        {subjectLabels[log.entityType] ?? log.entityType}
                        {log.entityId ? ` #${log.entityId}` : ''}
                      </td>
                      <td className="py-2.5 text-xs font-medium text-slate-800">{log.createdBy}</td>
                      <td className="max-w-md truncate py-2.5 text-xs text-slate-500">
                        {log.newValues || strings.common.noneDash}
                      </td>
                    </tr>
                    {expandedId === log.id && (
                      <tr className="bg-slate-50/70">
                        <td colSpan={5} className="px-3 py-3">
                          <div className="grid gap-2 text-xs sm:grid-cols-2">
                            <div>
                              <div className="font-semibold text-slate-600">Before</div>
                              <pre className="mt-1 whitespace-pre-wrap break-all rounded-lg bg-white p-2 font-mono text-[11px] text-slate-700 ring-1 ring-slate-200">
                                {log.oldValues || 'Nothing recorded'}
                              </pre>
                            </div>
                            <div>
                              <div className="font-semibold text-slate-600">After</div>
                              <pre className="mt-1 whitespace-pre-wrap break-all rounded-lg bg-white p-2 font-mono text-[11px] text-slate-700 ring-1 ring-slate-200">
                                {log.newValues || 'Nothing recorded'}
                              </pre>
                            </div>
                          </div>
                        </td>
                      </tr>
                    )}
                  </Fragment>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </Panel>
    </div>
  );
}
