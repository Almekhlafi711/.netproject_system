import { useEffect, useRef, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { AlarmClock, Bell, BellOff, CheckCheck, CircleCheck, CircleX, FileClock, Megaphone, ShieldAlert } from "lucide-react";
import { can, Permissions } from "@smartrep/shared";
import { useAuth } from "../lib/auth";
import { useOnlineUsers } from "../lib/realtime";
import { alertsApi, alertTab, type AlertItem } from "../lib/alerts";
import { fmtRelative } from "../lib/format";
import { useWorkspace } from "../workspace/workspace";
import { archiveApi, formatDateTime } from "../features/archive/archive-api";
import { initials, messagesApi, timeOf } from "../features/messages/messages-api";
import { requestChat } from "../features/messages/messages-screen";
import { Skeleton } from "./ui/motion";

/**
 * مركز التنبيهات في الرأس: كل ما ينتظر المستخدم في مكان واحد —
 * محادثات غير مقروءة، إعلانات جديدة، وطلبات تعديل أرشيف بانتظار مراجعته.
 * الجرس يهتز ويُظهر نبضة عند وصول جديد.
 */
export function NotificationsMenu({ pulse }: { pulse: number }) {
  const { user } = useAuth();
  const { open } = useWorkspace();
  const [isOpen, setIsOpen] = useState(false);
  const [shake, setShake] = useState(false);
  const rootRef = useRef<HTMLDivElement>(null);
  const online = useOnlineUsers();

  const canMessage = can(user, Permissions.notifications.messages);
  const canReview = can(user, Permissions.archive.review);

  const contacts = useQuery({ queryKey: ["notify", "contacts"], queryFn: messagesApi.contacts, enabled: canMessage, staleTime: 30_000 });
  const broadcasts = useQuery({ queryKey: ["notify", "broadcasts"], queryFn: messagesApi.broadcasts, enabled: canMessage, staleTime: 30_000 });
  const reviews = useQuery({
    queryKey: ["archive", "requests", "Pending"],
    queryFn: () => archiveApi.requests("Pending"),
    enabled: canReview,
    refetchInterval: 60_000,
  });

  const queryClient = useQueryClient();
  const alerts = useQuery({ queryKey: ["notify", "alerts"], queryFn: alertsApi.feed, staleTime: 30_000 });
  const readAll = useMutation({ mutationFn: alertsApi.readAll, onSuccess: () => void queryClient.invalidateQueries({ queryKey: ["notify", "alerts"] }) });
  const openAlert = (a: AlertItem) => {
    if (!a.isRead) void alertsApi.read(a.id).then(() => queryClient.invalidateQueries({ queryKey: ["notify", "alerts"] }));
    const tab = alertTab(a);
    if (tab) open(tab);
  };
  const unreadAlerts = alerts.data?.unread ?? 0;

  const unreadChats = (contacts.data ?? []).filter((c) => c.unreadCount > 0);
  const unreadBroadcasts = (broadcasts.data ?? []).filter((b) => b.unreadCount > 0);
  const pendingReviews = (reviews.data?.items ?? []).filter((r) => r.canReview);
  const count = unreadAlerts + unreadChats.length + unreadBroadcasts.length + pendingReviews.length;
  const loading = (canMessage && contacts.isPending) || (canReview && reviews.isPending);

  // هزّة الجرس عند كل وصول جديد
  useEffect(() => {
    if (!pulse) return;
    setShake(true);
    const t = setTimeout(() => setShake(false), 900);
    return () => clearTimeout(t);
  }, [pulse]);

  // الإغلاق بالنقر خارج القائمة أو Esc
  useEffect(() => {
    if (!isOpen) return;
    const onDown = (e: MouseEvent) => {
      if (!rootRef.current?.contains(e.target as Node)) setIsOpen(false);
    };
    const onKey = (e: KeyboardEvent) => {
      if (e.key === "Escape") setIsOpen(false);
    };
    document.addEventListener("mousedown", onDown);
    document.addEventListener("keydown", onKey);
    return () => {
      document.removeEventListener("mousedown", onDown);
      document.removeEventListener("keydown", onKey);
    };
  }, [isOpen]);

  const go = (action: () => void) => {
    action();
    setIsOpen(false);
  };

  return (
    <div ref={rootRef} className="relative">
      <button
        onClick={() => setIsOpen((v) => !v)}
        aria-haspopup="dialog"
        aria-expanded={isOpen}
        aria-label={count ? `التنبيهات: ${count}` : "التنبيهات"}
        title="التنبيهات"
        className={`relative rounded-lg p-2 text-white/80 transition hover:bg-white/10 hover:text-white ${isOpen ? "bg-white/10 text-white" : ""}`}
      >
        <Bell className={`size-5 ${shake ? "bell-shake" : ""}`} />
        {count > 0 && (
          <span key={count} className="animate-pop absolute -end-0.5 -top-0.5 grid h-5 min-w-5 place-items-center rounded-full bg-danger px-1 text-[11px] font-bold text-white ring-2 ring-header">
            {count > 99 ? "99+" : count}
          </span>
        )}
        {shake && <span className="animate-ring pointer-events-none absolute inset-1 rounded-full" />}
      </button>

      {isOpen && (
        <div role="dialog" aria-label="التنبيهات" className="animate-scale-in absolute end-0 top-12 z-50 w-[23rem] max-w-[calc(100vw-1.5rem)] origin-top-left overflow-hidden rounded-2xl bg-surface text-fg shadow-pop ring-1 ring-line">
          <div className="flex items-center justify-between border-b border-line px-4 py-3">
            <p className="font-bold">التنبيهات</p>
            {count > 0 && <span className="rounded-full bg-danger-soft px-2 py-0.5 text-xs font-bold text-danger">{count} جديد</span>}
          </div>

          <div className="max-h-[26rem] overflow-auto">
            {loading && (
              <div className="space-y-3 p-4">
                {[0, 1, 2].map((i) => (
                  <div key={i} className="flex items-center gap-3"><Skeleton className="size-10 !rounded-full" /><div className="flex-1 space-y-2"><Skeleton className="h-3 w-1/2" /><Skeleton className="h-2.5 w-3/4" /></div></div>
                ))}
              </div>
            )}

            {(alerts.data?.items.length ?? 0) > 0 && (
              <Section title="الإشعارات" action={unreadAlerts > 0 ? <button onClick={() => readAll.mutate()} className="text-[11px] font-semibold text-primary hover:underline">تعليم الكل مقروءاً</button> : undefined}>
                {alerts.data!.items.slice(0, 8).map((a) => (
                  <Item key={a.id} onClick={() => go(() => openAlert(a))} unread={!a.isRead}
                    icon={<AlertIcon alert={a} />} title={a.title} detail={a.body} time={fmtRelative(a.createdAtUtc)} />
                ))}
              </Section>
            )}

            {!loading && count === 0 && (alerts.data?.items.length ?? 0) === 0 && (
              <div className="animate-in flex flex-col items-center gap-2 px-6 py-10 text-center">
                <span className="grid size-14 place-items-center rounded-full bg-success-soft text-success"><CheckCheck className="size-6" /></span>
                <p className="font-semibold">لا شيء بانتظارك</p>
                <p className="text-xs text-muted">كل الرسائل مقروءة ولا طلبات تحتاج مراجعتك.</p>
              </div>
            )}

            {pendingReviews.length > 0 && (
              <Section title="بانتظار مراجعتك">
                {pendingReviews.slice(0, 5).map((r) => (
                  <Item key={r.id} onClick={() => go(() => open({ key: "archive.requests", screen: "archive.requests", title: "طلبات التعديل" }))}
                    icon={<span className="grid size-10 place-items-center rounded-full bg-warning-soft text-warning"><FileClock className="size-5" /></span>}
                    title={r.recordTitle} detail={`طلب تعديل من ${r.requestedByName}: ${r.reason}`} time={formatDateTime(r.requestedAtUtc)} />
                ))}
              </Section>
            )}

            {unreadChats.length > 0 && (
              <Section title="محادثات غير مقروءة">
                {unreadChats.slice(0, 6).map((c) => (
                  <Item key={c.userId}
                    onClick={() => go(() => {
                      open({ key: "comms.messages", screen: "comms.messages", title: "المحادثات" });
                      requestChat(c.userId);
                    })}
                    icon={
                      <span className="relative">
                        <span className="grid size-10 place-items-center rounded-full bg-primary-soft text-sm font-bold text-primary">{initials(c.fullName)}</span>
                        {online.has(c.userId) && <span className="absolute bottom-0 end-0 size-2.5 rounded-full bg-success ring-2 ring-surface" />}
                      </span>
                    }
                    title={c.fullName} detail={c.lastMessagePreview ?? ""} time={c.lastMessageAtUtc ? timeOf(c.lastMessageAtUtc) : ""} badge={c.unreadCount} />
                ))}
              </Section>
            )}

            {unreadBroadcasts.length > 0 && (
              <Section title="إعلانات جديدة">
                {unreadBroadcasts.slice(0, 4).map((b) => (
                  <Item key={b.conversationId} onClick={() => go(() => open({ key: "comms.broadcasts", screen: "comms.broadcasts", title: "الإعلانات" }))}
                    icon={<span className="grid size-10 place-items-center rounded-full bg-info-soft text-info"><Megaphone className="size-5" /></span>}
                    title={b.subject} detail={`من ${b.senderName}`} time={timeOf(b.lastMessageAtUtc)} badge={b.unreadCount} />
                ))}
              </Section>
            )}

            {!canMessage && !canReview && (
              <div className="flex flex-col items-center gap-2 px-6 py-10 text-center text-muted">
                <BellOff className="size-6" />
                <p className="text-sm">لا تنبيهات متاحة لدورك.</p>
              </div>
            )}
          </div>
        </div>
      )}
    </div>
  );
}

function AlertIcon({ alert }: { alert: AlertItem }) {
  const style = alert.kind.endsWith("approve") ? { Icon: CircleCheck, tone: "bg-success-soft text-success" }
    : alert.kind.endsWith("reject") ? { Icon: CircleX, tone: "bg-danger-soft text-danger" }
    : alert.kind.endsWith("escalated") || alert.level === "Critical" ? { Icon: AlarmClock, tone: "bg-danger-soft text-danger" }
    : { Icon: ShieldAlert, tone: "bg-warning-soft text-warning" };
  return <span className={`grid size-10 shrink-0 place-items-center rounded-full ${style.tone}`}><style.Icon className="size-5" /></span>;
}

function Section({ title, children, action }: { title: string; children: React.ReactNode; action?: React.ReactNode }) {
  return (
    <div className="border-b border-line last:border-b-0">
      <p className="flex items-center justify-between px-4 pb-1 pt-3 text-[11px] font-bold text-faint">{title}{action}</p>
      <ul className="pb-1">{children}</ul>
    </div>
  );
}

function Item({ icon, title, detail, time, badge, onClick, unread }: { icon: React.ReactNode; title: string; detail: string; time: string; badge?: number; onClick: () => void; unread?: boolean }) {
  return (
    <li>
      <button onClick={onClick} className={`flex w-full items-center gap-3 px-4 py-2.5 text-start transition hover:bg-surface-alt ${unread ? "bg-primary-soft/40" : ""}`}>
        {icon}
        <span className="min-w-0 flex-1">
          <span className="flex items-center justify-between gap-2">
            <span className="truncate text-sm font-semibold">{title}</span>
            <span className="shrink-0 text-[11px] text-faint">{time}</span>
          </span>
          <span className="mt-0.5 flex items-center justify-between gap-2">
            <span className="truncate text-xs text-muted">{detail}</span>
            {!!badge && <span className="grid h-5 min-w-5 shrink-0 place-items-center rounded-full bg-primary px-1.5 text-[11px] font-bold text-primary-fg">{badge}</span>}
          </span>
        </span>
      </button>
    </li>
  );
}
