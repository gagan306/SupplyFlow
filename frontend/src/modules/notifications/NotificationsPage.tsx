import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Bell, CheckCheck, MessageSquare } from 'lucide-react';
import { apiRequest } from '@/shared/api/httpClient';
import {
  ErrorBanner,
  LoadingState,
  ModuleHeader,
  Panel,
  StatusBadge,
} from '@/shared/ui/UiPrimitives';
import { formatShortDate, strings } from '@/content/strings';

interface NotificationRow {
  id: number;
  type: string;
  title: string;
  body: string;
  isRead: boolean;
  createdAt: string;
}

interface ConversationRow {
  id: number;
  conversationType: string;
  title: string;
  requestId: number | null;
}

export default function NotificationsPage() {
  const qc = useQueryClient();
  const notifQuery = useQuery({
    queryKey: ['my-notifications'],
    queryFn: () => apiRequest<NotificationRow[]>('/api/v1/notifications'),
  });
  const convQuery = useQuery({
    queryKey: ['my-conversations'],
    queryFn: () => apiRequest<ConversationRow[]>('/api/v1/notifications/conversations'),
  });

  const markRead = useMutation({
    mutationFn: (id: number) =>
      apiRequest(`/api/v1/notifications/${id}/read`, { method: 'POST' }),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: ['my-notifications'] });
      void qc.invalidateQueries({ queryKey: ['dashboard-summary'] });
    },
  });

  if (notifQuery.isLoading) return <LoadingState />;
  if (notifQuery.error) return <ErrorBanner message={strings.notifications.loadError} />;

  return (
    <div className="space-y-6">
      <ModuleHeader
        eyebrow={strings.notifications.eyebrow}
        title={strings.notifications.title}
        description={strings.notifications.description}
      />

      <div className="grid gap-6 lg:grid-cols-12">
        <div className="lg:col-span-7">
          <Panel title={strings.notifications.alertsTitle}>
            {(notifQuery.data ?? []).length === 0 ? (
              <p className="py-6 text-center text-sm text-slate-500">
                {strings.notifications.emptyAlerts}
              </p>
            ) : (
              <div className="space-y-3">
                {(notifQuery.data ?? []).map((n) => (
                  <div
                    key={n.id}
                    className={`flex items-start justify-between gap-4 rounded-xl border p-3.5 ${
                      n.isRead ? 'border-slate-200 bg-white' : 'border-teal-200 bg-teal-50/40'
                    }`}
                  >
                    <div className="flex items-start gap-3">
                      <Bell className="mt-0.5 h-4 w-4 shrink-0 text-teal-700" />
                      <div>
                        <div className="text-sm font-bold text-slate-900">{n.title}</div>
                        <p className="mt-0.5 text-xs text-slate-600">{n.body}</p>
                        <div className="mt-1 font-mono text-xs text-slate-400">
                          {formatShortDate(n.createdAt)}
                        </div>
                      </div>
                    </div>
                    {!n.isRead ? (
                      <button
                        type="button"
                        onClick={() => markRead.mutate(n.id)}
                        className="inline-flex shrink-0 items-center gap-1 rounded-lg border border-teal-300 bg-white px-2.5 py-1 text-xs font-semibold text-teal-800 hover:bg-teal-50"
                      >
                        <CheckCheck className="h-3.5 w-3.5" />
                        {strings.notifications.markAsReadButton}
                      </button>
                    ) : (
                      <StatusBadge label={strings.notifications.readBadge} tone="slate" />
                    )}
                  </div>
                ))}
              </div>
            )}
          </Panel>
        </div>

        <div className="lg:col-span-5">
          <Panel title={strings.notifications.messagesTitle}>
            {(convQuery.data ?? []).length === 0 ? (
              <p className="py-6 text-center text-sm text-slate-500">
                {strings.notifications.emptyMessages}
              </p>
            ) : (
              <div className="space-y-2.5">
                {(convQuery.data ?? []).map((c) => (
                  <div
                    key={c.id}
                    className="flex items-center justify-between rounded-xl border border-slate-200 p-3"
                  >
                    <div className="flex items-center gap-2.5">
                      <MessageSquare className="h-4 w-4 text-indigo-600" />
                      <div className="text-sm font-semibold text-slate-900">{c.title}</div>
                    </div>
                    {c.requestId && (
                      <StatusBadge label={strings.notifications.linkedRequestPrefix} tone="indigo" />
                    )}
                  </div>
                ))}
              </div>
            )}
          </Panel>
        </div>
      </div>
    </div>
  );
}
