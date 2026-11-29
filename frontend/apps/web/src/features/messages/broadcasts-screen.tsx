import { useState } from "react";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Megaphone, Users } from "lucide-react";
import { can, Permissions } from "@smartrep/shared";
import { useAuth } from "../../lib/auth";
import { Button } from "../../components/ui/button";
import { Card, EmptyState } from "../../components/ui/card";
import { Badge } from "../../components/ui/fields";
import { PageHeader } from "../../components/ui/page-header";
import { createScreenRequest } from "../../workspace/screen-request";
import { BroadcastComposer } from "./broadcast-composer";
import { dayLabel, messagesApi, timeOf, type Broadcast } from "./messages-api";

// بدء إعلان جديد من خارج الشاشة (لوحة الأوامر)
const newBroadcastRequest = createScreenRequest<true>("new-broadcast");
export const requestNewBroadcast = () => newBroadcastRequest.request(true);

/** الإعلانات: ما وصلني وما أرسلته، مع فتح النص كاملاً وتعليمه مقروءاً. */
export function BroadcastsScreen() {
  const { user } = useAuth();
  const queryClient = useQueryClient();
  const [composerOpen, setComposerOpen] = useState(false);
  const [openId, setOpenId] = useState<string | null>(null);
  newBroadcastRequest.useHandler(() => can(user, Permissions.notifications.broadcast) && setComposerOpen(true));

  const broadcasts = useQuery({ queryKey: ["notify", "broadcasts"], queryFn: messagesApi.broadcasts, refetchInterval: 120_000 }); // التحديث الفعلي لحظي عبر SignalR
  const contacts = useQuery({ queryKey: ["notify", "contacts"], queryFn: messagesApi.contacts, enabled: composerOpen });
  const body = useQuery({ queryKey: ["notify", "messages", openId], queryFn: () => messagesApi.messages(openId!), enabled: !!openId });

  const toggle = async (b: Broadcast) => {
    const next = openId === b.conversationId ? null : b.conversationId;
    setOpenId(next);
    if (next && b.unreadCount > 0) {
      await messagesApi.markRead(b.conversationId);
      await queryClient.invalidateQueries({ queryKey: ["notify"] });
    }
  };

  return (
    <section className="space-y-5">
      <PageHeader
        title="الإعلانات"
        breadcrumb={["المراسلات", "الإعلانات"]}
        subtitle={`${broadcasts.data?.length ?? 0} إعلان`}
        icon={<Megaphone className="size-5" />}
        actions={can(user, Permissions.notifications.broadcast) && (
          <Button variant="primary" icon={<Megaphone className="size-4" />} onClick={() => setComposerOpen(true)}>إعلان جديد</Button>
        )}
      />

      <Card padded={false}>
        {broadcasts.data?.length === 0 && <EmptyState icon={<Megaphone className="size-6" />} title="لا توجد إعلانات" description="الإعلانات الموجهة لك أو لفريقك ستظهر هنا." />}
        <ul className="divide-y divide-line">
          {broadcasts.data?.map((b) => (
            <li key={b.conversationId}>
              <button onClick={() => void toggle(b)} className="flex w-full items-start gap-4 px-5 py-4 text-start transition hover:bg-surface-alt">
                <span className={`mt-0.5 grid size-10 shrink-0 place-items-center rounded-xl ${b.unreadCount ? "bg-primary text-primary-fg" : "bg-primary-soft text-primary"}`}>
                  <Megaphone className="size-5" />
                </span>
                <span className="min-w-0 flex-1">
                  <span className="flex flex-wrap items-center gap-2">
                    <span className={`text-sm ${b.unreadCount ? "font-bold" : "font-semibold"}`}>{b.subject}</span>
                    <Badge tone="blue">{b.audience}</Badge>
                    {b.unreadCount > 0 && <Badge tone="red" dot>جديد</Badge>}
                  </span>
                  <span className="mt-1 block text-xs text-muted">
                    من {b.senderName} · {dayLabel(b.lastMessageAtUtc)} {timeOf(b.lastMessageAtUtc)} ·{" "}
                    <Users className="inline size-3" /> {b.recipientsCount} مستلم
                  </span>
                  {openId === b.conversationId ? (
                    <span className="mt-3 block whitespace-pre-wrap rounded-xl bg-surface-alt p-4 text-sm leading-7 text-fg">
                      {body.data?.items.map((m) => m.body).join("\n\n") ?? "…"}
                    </span>
                  ) : (
                    b.lastMessagePreview && <span className="mt-1 block truncate text-sm text-muted">{b.lastMessagePreview}</span>
                  )}
                </span>
              </button>
            </li>
          ))}
        </ul>
      </Card>

      <BroadcastComposer open={composerOpen} onClose={() => setComposerOpen(false)} contacts={contacts.data ?? []} />
    </section>
  );
}
