import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Bell, CheckCheck, MessageSquare, Send, Trash2 } from 'lucide-react';
import { apiRequest } from '@/shared/api/httpClient';
import { useAuth } from '@/shared/auth/AuthContext';
import {
  Button,
  EmptyState,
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

interface MessageRow {
  id: number;
  conversationId: number;
  senderId: number;
  body: string;
  sentAt: string;
  editedAt: string | null;
  isDeleted: boolean;
}

interface PreferenceRow {
  id: number;
  type: string;
  isEnabled: boolean;
}

interface UserLookup {
  id: number;
  fullName: string;
}

const PREFERENCE_TYPES = [
  { type: 'SupplyRequest', label: 'Supply request updates' },
  { type: 'ShipmentDispatched', label: 'Shipments on the way' },
  { type: 'ShipmentReceived', label: 'Shipments received' },
  { type: 'AssetCheckedOut', label: 'Items checked out' },
  { type: 'LoanOverdue', label: 'Late borrowed items' },
  { type: 'LowStock', label: 'Low stock warnings' },
];

export default function NotificationsPage() {
  const { session } = useAuth();
  const qc = useQueryClient();
  const [selectedConversation, setSelectedConversation] = useState<ConversationRow | null>(null);
  const [messageDraft, setMessageDraft] = useState('');
  const [actionError, setActionError] = useState<string | null>(null);

  const notifQuery = useQuery({
    queryKey: ['my-notifications'],
    queryFn: () => apiRequest<NotificationRow[]>('/api/v1/notifications'),
    refetchInterval: 15000,
  });
  const convQuery = useQuery({
    queryKey: ['my-conversations'],
    queryFn: () => apiRequest<ConversationRow[]>('/api/v1/notifications/conversations'),
    refetchInterval: 30000,
  });
  const prefsQuery = useQuery({
    queryKey: ['notification-preferences'],
    queryFn: () => apiRequest<PreferenceRow[]>('/api/v1/notifications/preferences'),
  });
  const usersQuery = useQuery({
    queryKey: ['notifications-users-lookup'],
    queryFn: () => apiRequest<UserLookup[]>('/api/v1/users/directory'),
  });
  const messagesQuery = useQuery({
    queryKey: ['conversation-messages', selectedConversation?.id],
    queryFn: () => apiRequest<MessageRow[]>(`/api/v1/notifications/conversations/${selectedConversation?.id}/messages`),
    enabled: selectedConversation !== null,
    refetchInterval: selectedConversation ? 10000 : false,
  });

  const onError = (err: unknown) => {
    setActionError(err instanceof Error ? err.message : strings.common.genericError);
  };

  const invalidateNotifications = () => {
    void qc.invalidateQueries({ queryKey: ['my-notifications'] });
    void qc.invalidateQueries({ queryKey: ['dashboard-summary'] });
  };

  const markRead = useMutation({
    mutationFn: (id: number) => apiRequest(`/api/v1/notifications/${id}/read`, { method: 'POST' }),
    onSuccess: invalidateNotifications,
    onError,
  });

  const markAllRead = useMutation({
    mutationFn: () => apiRequest('/api/v1/notifications/read-all', { method: 'POST' }),
    onSuccess: invalidateNotifications,
    onError,
  });

  const deleteNotification = useMutation({
    mutationFn: (id: number) => apiRequest<void>(`/api/v1/notifications/${id}`, { method: 'DELETE' }),
    onSuccess: invalidateNotifications,
    onError,
  });

  const upsertPreference = useMutation({
    mutationFn: (payload: { type: string; isEnabled: boolean }) =>
      apiRequest('/api/v1/notifications/preferences', {
        method: 'PUT',
        body: JSON.stringify(payload),
      }),
    onSuccess: () => void qc.invalidateQueries({ queryKey: ['notification-preferences'] }),
    onError,
  });

  const sendMessage = useMutation({
    mutationFn: () =>
      apiRequest(`/api/v1/notifications/conversations/${selectedConversation?.id}/messages`, {
        method: 'POST',
        body: JSON.stringify({ body: messageDraft }),
      }),
    onSuccess: () => {
      setMessageDraft('');
      void qc.invalidateQueries({ queryKey: ['conversation-messages', selectedConversation?.id] });
    },
    onError,
  });

  const deleteMessage = useMutation({
    mutationFn: (id: number) => apiRequest<void>(`/api/v1/notifications/messages/${id}`, { method: 'DELETE' }),
    onSuccess: () => void qc.invalidateQueries({ queryKey: ['conversation-messages', selectedConversation?.id] }),
    onError,
  });

  if (notifQuery.isLoading) return <LoadingState />;
  if (notifQuery.error) return <ErrorBanner message={strings.notifications.loadError} />;

  const userMap = new Map((usersQuery.data ?? []).map((u) => [u.id, u.fullName]));
  const prefMap = new Map((prefsQuery.data ?? []).map((p) => [p.type, p]));
  const unreadCount = (notifQuery.data ?? []).filter((n) => !n.isRead).length;

  return (
    <div className="space-y-6">
      <ModuleHeader
        eyebrow={strings.notifications.eyebrow}
        title={strings.notifications.title}
        description={strings.notifications.description}
        actions={
          unreadCount > 0 && (
            <Button
              size="sm"
              variant="secondary"
              icon={<CheckCheck className="h-3.5 w-3.5" />}
              onClick={() => markAllRead.mutate()}
              loading={markAllRead.isPending}
            >
              Mark all read ({unreadCount})
            </Button>
          )
        }
      />

      {actionError && <ErrorBanner message={actionError} />}

      <div className="grid gap-6 lg:grid-cols-12">
        <div className="space-y-6 lg:col-span-7">
          <Panel
            title={strings.notifications.alertsTitle}
            right={<StatusBadge label={`${unreadCount} unread`} tone={unreadCount ? 'amber' : 'slate'} />}
          >
            {(notifQuery.data ?? []).length === 0 ? (
              <EmptyState title={strings.notifications.emptyAlerts} icon={<Bell className="h-6 w-6" />} />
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
                    <div className="flex shrink-0 items-center gap-1">
                      {!n.isRead ? (
                        <button
                          type="button"
                          onClick={() => markRead.mutate(n.id)}
                          className="inline-flex items-center gap-1 rounded-lg border border-teal-300 bg-white px-2.5 py-1 text-xs font-semibold text-teal-800 hover:bg-teal-50"
                        >
                          <CheckCheck className="h-3.5 w-3.5" />
                          {strings.notifications.markAsReadButton}
                        </button>
                      ) : (
                        <StatusBadge label={strings.notifications.readBadge} tone="slate" />
                      )}
                      <button
                        type="button"
                        onClick={() => deleteNotification.mutate(n.id)}
                        className="rounded-lg p-1.5 text-slate-400 hover:bg-rose-50 hover:text-rose-700"
                        aria-label="Delete alert"
                      >
                        <Trash2 className="h-3.5 w-3.5" />
                      </button>
                    </div>
                  </div>
                ))}
              </div>
            )}
          </Panel>

          <Panel title="Alert settings" subtitle="Choose which alerts you want to see.">
            <div className="divide-y divide-slate-100">
              {PREFERENCE_TYPES.map((pref) => {
                const current = prefMap.get(pref.type);
                const enabled = current ? current.isEnabled : true;
                return (
                  <label
                    key={pref.type}
                    className="flex cursor-pointer items-center justify-between gap-3 py-2.5 first:pt-0 last:pb-0"
                  >
                    <span className="text-sm text-slate-700">{pref.label}</span>
                    <input
                      type="checkbox"
                      checked={enabled}
                      onChange={(e) => upsertPreference.mutate({ type: pref.type, isEnabled: e.target.checked })}
                      className="h-4 w-4 rounded border-slate-300 text-teal-600"
                    />
                  </label>
                );
              })}
            </div>
          </Panel>
        </div>

        <div className="lg:col-span-5">
          <Panel
            title={selectedConversation ? selectedConversation.title : strings.notifications.messagesTitle}
            right={
              selectedConversation && (
                <Button size="sm" variant="ghost" onClick={() => setSelectedConversation(null)}>
                  Back
                </Button>
              )
            }
          >
            {!selectedConversation ? (
              (convQuery.data ?? []).length === 0 ? (
                <EmptyState title={strings.notifications.emptyMessages} icon={<MessageSquare className="h-6 w-6" />} />
              ) : (
                <div className="space-y-2.5">
                  {(convQuery.data ?? []).map((c) => (
                    <button
                      key={c.id}
                      type="button"
                      onClick={() => setSelectedConversation(c)}
                      className="flex w-full items-center justify-between rounded-xl border border-slate-200 p-3 text-left transition hover:border-teal-500 hover:bg-teal-50/40"
                    >
                      <div className="flex items-center gap-2.5">
                        <MessageSquare className="h-4 w-4 text-indigo-600" />
                        <div className="text-sm font-semibold text-slate-900">{c.title}</div>
                      </div>
                      {c.requestId && <StatusBadge label={strings.notifications.linkedRequestPrefix} tone="indigo" />}
                    </button>
                  ))}
                </div>
              )
            ) : (
              <div className="flex h-[28rem] flex-col">
                <div className="flex-1 space-y-2.5 overflow-y-auto pr-1">
                  {messagesQuery.isLoading ? (
                    <LoadingState />
                  ) : (messagesQuery.data ?? []).length === 0 ? (
                    <p className="py-6 text-center text-sm text-slate-500">No messages yet. Say hello.</p>
                  ) : (
                    (messagesQuery.data ?? []).map((message) => {
                      const mine = message.senderId === session?.userId;
                      return (
                        <div
                          key={message.id}
                          className={`group rounded-xl border p-3 ${
                            mine ? 'border-teal-200 bg-teal-50/50' : 'border-slate-200 bg-white'
                          }`}
                        >
                          <div className="flex items-center justify-between gap-2">
                            <span className="text-xs font-bold text-slate-800">
                              {mine ? strings.common.youLabel : userMap.get(message.senderId) ?? strings.common.staffMemberFallback}
                            </span>
                            <div className="flex items-center gap-1.5">
                              <span className="text-[10px] text-slate-400">{formatShortDate(message.sentAt)}</span>
                              {mine && (
                                <button
                                  type="button"
                                  onClick={() => deleteMessage.mutate(message.id)}
                                  className="rounded p-0.5 text-slate-400 opacity-0 transition hover:text-rose-600 group-hover:opacity-100"
                                  aria-label="Delete message"
                                >
                                  <Trash2 className="h-3 w-3" />
                                </button>
                              )}
                            </div>
                          </div>
                          <p className="mt-1 text-sm text-slate-700">{message.body}</p>
                        </div>
                      );
                    })
                  )}
                </div>
                <form
                  onSubmit={(e) => {
                    e.preventDefault();
                    if (messageDraft.trim()) sendMessage.mutate();
                  }}
                  className="mt-3 flex gap-2 border-t border-slate-100 pt-3"
                >
                  <input
                    value={messageDraft}
                    onChange={(e) => setMessageDraft(e.target.value)}
                    placeholder="Write a message..."
                    className="w-full rounded-lg border border-slate-300 px-3 py-2 text-sm outline-none focus:border-teal-600"
                  />
                  <Button
                    type="submit"
                    size="sm"
                    icon={<Send className="h-3.5 w-3.5" />}
                    loading={sendMessage.isPending}
                    disabled={!messageDraft.trim()}
                  >
                    Send
                  </Button>
                </form>
              </div>
            )}
          </Panel>
        </div>
      </div>
    </div>
  );
}
