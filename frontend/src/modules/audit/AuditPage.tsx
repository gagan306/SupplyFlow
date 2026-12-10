import { useQuery } from '@tanstack/react-query';
import { apiRequest } from '@/shared/api/httpClient';
import {
  ErrorBanner,
  LoadingState,
  ModuleHeader,
  Panel,
  StatusBadge,
} from '@/shared/ui/UiPrimitives';
import { enumLabels, formatShortDate, mapLabel, strings } from '@/content/strings';

interface AuditRow {
  id: number;
  organizationId: number | null;
  action: string;
  entityType: string;
  entityId: string;
  newValues: string | null;
  createdBy: string;
  createdAt: string;
}

const subjectLabels: Record<string, string> = {
  AppUser: 'User account',
  Organization: 'Organization',
  OrgUnit: 'Branch or department',
  Loan: 'Borrowed item',
  SupplyRequest: 'Request for items',
};

export default function AuditPage() {
  const logsQuery = useQuery({
    queryKey: ['audit-logs'],
    queryFn: () => apiRequest<AuditRow[]>('/api/v1/audit/logs?limit=50'),
  });

  if (logsQuery.isLoading) return <LoadingState />;
  if (logsQuery.error) return <ErrorBanner message={strings.audit.loadError} />;

  return (
    <div className="space-y-6">
      <ModuleHeader
        eyebrow={strings.audit.eyebrow}
        title={strings.audit.title}
        description={strings.audit.description}
      />

      <Panel title={strings.audit.listTitle}>
        {(logsQuery.data ?? []).length === 0 ? (
          <p className="py-6 text-center text-sm text-slate-500">{strings.audit.emptyAudit}</p>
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
                {(logsQuery.data ?? []).map((log) => (
                  <tr key={log.id} className="hover:bg-slate-50/80">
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
                    </td>
                    <td className="py-2.5 text-xs font-medium text-slate-800">{log.createdBy}</td>
                    <td className="py-2.5 text-xs text-slate-500">
                      {log.newValues || strings.common.noneDash}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </Panel>
    </div>
  );
}
