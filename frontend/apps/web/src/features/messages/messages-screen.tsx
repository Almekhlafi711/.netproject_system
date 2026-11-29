import { useEffect, useMemo, useRef, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Check, CheckCheck, Clock3, Info, Megaphone, MessageSquareText, Search, SendHorizontal, Wifi, WifiOff, X } from "lucide-react";
import { can, errorMessage, Permissions } from "@smartrep/shared";
import { useAuth } from "../../lib/auth";
import { useWorkspace } from "../../workspace/workspace";
import { createScreenRequest } from "../../workspace/screen-request";
import { sendTyping, setViewingConversation, useConnectionStatus, useIsOnline, useTypingUser } from "../../lib/realtime";
import { Button } from "../../components/ui/button";
import { Skeleton, TypingDots, stagger } from "../../components/ui/motion";
import { toast } from "../../components/ui/toast";
import { BroadcastComposer } from "./broadcast-composer";
import { dayLabel, initials, messagesApi, roleLabels, timeOf, type ChatMessage, type Contact, type MessagesPage, type Priority } from "./messages-api";
import { LOCALE } from "../../lib/format";

type RoleTab = "all" | "reps" | "supervisors" | "management";

const roleTabs: { key: RoleTab; label: string; match: (roles: string[]) => boolean }[] = [
  { key: "all", label: "الكل", match: () => true },
  { key: "reps", label: "المناديب", match: (r) => r.includes("SalesRep") },
  { key: "supervisors", label: "المشرفون", match: (r) => r.includes("FieldSupervisor") },
  { key: "management", label: "الإدارة", match: (r) => !r.includes("SalesRep") && !r.includes("FieldSupervisor") },
];

const priorityLabels: Record<Priority, string> = { Normal: "عادي", High: "مهم", Urgent: "عاجل" };

// فتح محادثة شخص معيّن من خارج الشاشة (إشعار منبثق، قائمة التنبيهات)
const chatRequest = createScreenRequest<string>("open-chat");
export const requestChat = chatRequest.request;

/**
 * المحادثات (FR-39) بثلاثة أعمدة، لحظية بالكامل عبر SignalR:
 *  - الرسالة تظهر فور الضغط على «إرسال» (Optimistic UI) ثم تُؤكَّد من الخادم.
 *  - رسائل الطرف الآخر تصل فوراً دون تحديث، و«يكتب الآن…» يظهر أثناء كتابته.
 *  - النقطة الخضراء على الصورة = المستخدم متصل الآن.
 *  - علامة ✓✓ تتحول للأزرق لحظة قراءة الطرف الآخر.
 */
export function MessagesScreen() {
  const { user } = useAuth();
  const queryClient = useQueryClient();
  const status = useConnectionStatus();
  // التبويبات تبقى مركّبة وهي مخفية؛ لا نعلّم الرسائل مقروءة إلا والشاشة ظاهرة فعلاً
  const visible = useWorkspace().activeKey === "comms.messages";
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [search, setSearch] = useState("");
  const [tab, setTab] = useState<RoleTab>("all");
  const [draft, setDraft] = useState("");
  const [priority, setPriority] = useState<Priority>("Normal");
  const [showDetails, setShowDetails] = useState(false);
  const [composerOpen, setComposerOpen] = useState(false);
  const endRef = useRef<HTMLDivElement>(null);
  const inputRef = useRef<HTMLTextAreaElement>(null);

  // التحديث الدوري احتياطي فقط (كل دقيقة)؛ التحديث الفعلي يصل لحظياً عبر SignalR
  const contacts = useQuery({ queryKey: ["notify", "contacts"], queryFn: messagesApi.contacts, refetchInterval: 60_000 });
  const selected = contacts.data?.find((c) => c.userId === selectedId) ?? null;
  const conversationId = selected?.conversationId ?? null;

  const thread = useQuery({
    queryKey: ["notify", "messages", conversationId],
    queryFn: () => messagesApi.messages(conversationId!),
    enabled: !!conversationId,
  });

  const typingUser = useTypingUser(conversationId);
  const selectedOnline = useIsOnline(selectedId);

  chatRequest.useHandler((userId) => {
    setSelectedId(userId);
    setTab("all");
    setSearch("");
  });

  useEffect(() => {
    setViewingConversation(visible ? conversationId : null);
    return () => setViewingConversation(null);
  }, [conversationId, visible]);

  // فتح محادثة فيها رسائل غير مقروءة يعلّمها مقروءة (فيصل للمرسل إشعار القراءة لحظياً)
  const unreadInSelected = selected?.unreadCount ?? 0;
  useEffect(() => {
    if (visible && conversationId && unreadInSelected > 0) {
      void messagesApi.markRead(conversationId).then(() => {
        void queryClient.invalidateQueries({ queryKey: ["notify", "contacts"] });
        void queryClient.invalidateQueries({ queryKey: ["notify", "unread"] });
      });
    }
  }, [visible, conversationId, unreadInSelected, thread.data?.items.length, queryClient]);

  useEffect(() => {
    endRef.current?.scrollIntoView({ behavior: "smooth", block: "end" });
  }, [thread.data?.items.length, typingUser]);

  useEffect(() => {
    if (selectedId) inputRef.current?.focus();
  }, [selectedId]);

  const send = useMutation({
    mutationFn: (vars: { body: string; priority: Priority; tempId: string }) =>
      messagesApi.send(conversationId ? { conversationId, body: vars.body, priority: vars.priority } : { recipientId: selectedId!, body: vars.body, priority: vars.priority }),

    // تظهر الرسالة فوراً بحالة «قيد الإرسال» قبل رد الخادم
    onMutate: (vars) => {
      if (!conversationId) return;
      const temp: ChatMessage = {
        id: vars.tempId, conversationId, senderId: user!.id, senderName: user!.fullName, body: vars.body,
        priority: vars.priority, sentAtUtc: new Date().toISOString(), isMine: true, isRead: false,
      };
      queryClient.setQueryData<MessagesPage>(["notify", "messages", conversationId], (page) => page && { ...page, items: [...page.items, temp] });
    },
    onSuccess: (saved, vars) => {
      queryClient.setQueryData<MessagesPage>(["notify", "messages", saved.conversationId], (page) => {
        if (!page) return page;
        const withoutTemp = page.items.filter((m) => m.id !== vars.tempId);
        return { ...page, items: withoutTemp.some((m) => m.id === saved.id) ? withoutTemp : [...withoutTemp, saved] };
      });
      void queryClient.invalidateQueries({ queryKey: ["notify", "contacts"] });
    },
    onError: (error, vars) => {
      if (conversationId) {
        queryClient.setQueryData<MessagesPage>(["notify", "messages", conversationId], (page) => page && { ...page, items: page.items.filter((m) => m.id !== vars.tempId) });
      }
      setDraft(vars.body);
      toast.error("تعذر إرسال الرسالة", errorMessage(error));
    },
  });

  const submit = () => {
    const body = draft.trim();
    if (!body || !selectedId) return;
    send.mutate({ body, priority, tempId: `temp-${crypto.randomUUID()}` });
    setDraft("");
    setPriority("Normal");
  };

  const filtered = useMemo(() => {
    const rule = roleTabs.find((t) => t.key === tab)!;
    const term = search.trim();
    return (contacts.data ?? []).filter((c) => rule.match(c.roles) && (!term || c.fullName.includes(term)));
  }, [contacts.data, tab, search]);

  const counts = useMemo(
    () => Object.fromEntries(roleTabs.map((t) => [t.key, (contacts.data ?? []).filter((c) => t.match(c.roles)).length])) as Record<RoleTab, number>,
    [contacts.data],
  );

  return (
    <section className="flex h-[calc(100vh-11.5rem)] min-h-[520px] flex-col gap-3">
      <header className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-2xl font-bold">المحادثات</h1>
          <p className="flex items-center gap-2 text-sm text-muted">
            {contacts.data?.filter((c) => c.conversationId).length ?? 0} محادثة نشطة
            <ConnectionBadge status={status} />
          </p>
        </div>
        {can(user, Permissions.notifications.broadcast) && (
          <Button variant="primary" icon={<Megaphone className="size-4" />} onClick={() => setComposerOpen(true)}>إعلان جديد</Button>
        )}
      </header>

      <div className={`grid min-h-0 flex-1 overflow-hidden rounded-2xl bg-surface shadow-card ring-1 ring-line ${showDetails && selected ? "lg:grid-cols-[320px_1fr_280px]" : "lg:grid-cols-[320px_1fr]"}`}>
        {/* ===== جهات الاتصال ===== */}
        <aside className="flex min-h-0 flex-col border-e border-line">
          <div className="border-b border-line p-3">
            <div className="relative">
              <Search className="pointer-events-none absolute start-3 top-1/2 size-4 -translate-y-1/2 text-faint" aria-hidden />
              <input value={search} onChange={(e) => setSearch(e.target.value)} placeholder="بحث عن شخص…" aria-label="بحث عن شخص"
                className="w-full rounded-xl bg-surface-alt py-2.5 pe-3 ps-9 text-sm outline-none transition placeholder:text-faint focus:bg-surface focus:ring-2 focus:ring-primary/20" />
            </div>
          </div>
          <div role="tablist" className="flex border-b border-line">
            {roleTabs.map((t) => (
              <button key={t.key} role="tab" aria-selected={tab === t.key} onClick={() => setTab(t.key)}
                className={`-mb-px flex flex-1 items-center justify-center gap-1 border-b-2 py-2.5 text-xs transition ${tab === t.key ? "border-primary font-bold text-primary" : "border-transparent text-muted hover:text-fg"}`}>
                {t.label}
                <span className={`rounded-full px-1.5 text-[10px] tabular-nums transition ${tab === t.key ? "bg-primary text-primary-fg" : "bg-surface-alt"}`}>{counts[t.key]}</span>
              </button>
            ))}
          </div>
          <ul className="min-h-0 flex-1 overflow-auto">
            {contacts.isPending && Array.from({ length: 6 }, (_, i) => (
              <li key={i} className="flex items-center gap-3 px-4 py-3">
                <Skeleton className="size-11 !rounded-full" />
                <div className="flex-1 space-y-2"><Skeleton className="h-3 w-2/3" /><Skeleton className="h-2.5 w-1/2" /></div>
              </li>
            ))}
            {filtered.map((c, i) => (
              <ContactRow key={c.userId} contact={c} index={i} active={c.userId === selectedId} onClick={() => setSelectedId(c.userId)} />
            ))}
            {!contacts.isPending && filtered.length === 0 && <li className="p-6 text-center text-sm text-faint">لا يوجد أشخاص</li>}
          </ul>
        </aside>

        {/* ===== المحادثة ===== */}
        <div className="flex min-h-0 min-w-0 flex-col">
          {!selected ? (
            <div className="animate-in flex flex-1 flex-col items-center justify-center gap-3 text-center text-muted">
              <span className="relative grid size-24 place-items-center rounded-full bg-primary-soft text-primary">
                <MessageSquareText className="size-10" />
                <span className="absolute -end-1 top-2 size-4 rounded-full bg-success ring-4 ring-surface" />
              </span>
              <p className="text-lg font-bold text-fg">اختر شخصاً للبدء بالمراسلة</p>
              <p className="max-w-xs text-sm">الرسائل تصل لحظياً، وترى متى يقرأ الطرف الآخر رسالتك ومتى يكتب.</p>
            </div>
          ) : (
            <>
              <div className="flex items-center justify-between border-b border-line px-4 py-3">
                <div className="flex items-center gap-3">
                  <Avatar name={selected.fullName} active online={selectedOnline} />
                  <div>
                    <p className="text-sm font-bold">{selected.fullName}</p>
                    <p className="text-xs">
                      {typingUser ? (
                        <span className="flex items-center gap-1.5 font-semibold text-success">يكتب الآن <TypingDots /></span>
                      ) : selectedOnline ? (
                        <span className="text-success">متصل الآن</span>
                      ) : (
                        <span className="text-muted">{selected.roles.map((r) => roleLabels[r] ?? r).join("، ")}</span>
                      )}
                    </p>
                  </div>
                </div>
                <Button variant="ghost" size="sm" icon={<Info className="size-4" />} onClick={() => setShowDetails((v) => !v)} aria-label="التفاصيل" />
              </div>

              <div className="min-h-0 flex-1 space-y-1 overflow-auto px-5 py-4" style={{ background: "var(--sr-chat-bg)" }}>
                {!conversationId && (
                  <p className="animate-in mx-auto mt-10 w-fit rounded-xl bg-surface/80 px-4 py-2 text-sm text-muted shadow-card">ابدأ محادثة مع {selected.fullName} 👋</p>
                )}
                {thread.isPending && conversationId && (
                  <div className="space-y-3">
                    <Skeleton className="ms-auto h-12 w-1/2 !rounded-2xl" /><Skeleton className="h-10 w-2/5 !rounded-2xl" /><Skeleton className="ms-auto h-14 w-3/5 !rounded-2xl" />
                  </div>
                )}
                {thread.data?.items.map((m, i, all) => {
                  const showDay = i === 0 || dayLabel(all[i - 1]!.sentAtUtc) !== dayLabel(m.sentAtUtc);
                  const pending = m.id.startsWith("temp-");
                  return (
                    <div key={m.id}>
                      {showDay && (
                        <div className="my-3 flex justify-center">
                          <span className="rounded-lg bg-surface/90 px-3 py-1 text-[11px] font-medium text-muted shadow-card">{dayLabel(m.sentAtUtc)}</span>
                        </div>
                      )}
                      <div className={`animate-scale-in flex ${m.isMine ? "justify-start" : "justify-end"}`}>
                        <div
                          className={`max-w-[70%] rounded-2xl px-3.5 py-2 text-sm shadow-card transition-opacity ${m.isMine ? "rounded-ss-sm" : "rounded-se-sm"} ${pending ? "opacity-70" : ""}`}
                          style={{ background: m.isMine ? "var(--sr-bubble-mine)" : "var(--sr-bubble-other)" }}
                        >
                          {m.priority !== "Normal" && (
                            <span className={`mb-0.5 block text-[11px] font-bold ${m.priority === "Urgent" ? "text-danger" : "text-warning"}`}>● {priorityLabels[m.priority]}</span>
                          )}
                          <p className="whitespace-pre-wrap break-words leading-6">{m.body}</p>
                          <div className="mt-1 flex items-center justify-end gap-1 text-[10px] text-muted">
                            {timeOf(m.sentAtUtc)}
                            {m.isMine && (pending
                              ? <Clock3 className="size-3" aria-label="قيد الإرسال" />
                              : m.isRead
                                ? <CheckCheck className="animate-pop size-3.5 text-info" aria-label="مقروءة" />
                                : <Check className="size-3.5" aria-label="أُرسلت" />)}
                          </div>
                        </div>
                      </div>
                    </div>
                  );
                })}
                {typingUser && (
                  <div className="animate-scale-in flex justify-end">
                    <span className="rounded-2xl rounded-se-sm px-4 py-3 text-muted shadow-card" style={{ background: "var(--sr-bubble-other)" }}><TypingDots /></span>
                  </div>
                )}
                <div ref={endRef} />
              </div>

              <form
                className="flex items-end gap-2 border-t border-line bg-surface p-3"
                onSubmit={(e) => {
                  e.preventDefault();
                  submit();
                }}
              >
                <select value={priority} onChange={(e) => setPriority(e.target.value as Priority)} aria-label="أولوية الرسالة"
                  className={`h-11 rounded-xl border border-line bg-surface px-2 text-xs font-bold outline-none transition ${priority === "Urgent" ? "border-danger/40 text-danger" : priority === "High" ? "border-warning/40 text-warning" : "text-muted"}`}>
                  {(Object.keys(priorityLabels) as Priority[]).map((p) => <option key={p} value={p}>{priorityLabels[p]}</option>)}
                </select>
                <textarea
                  ref={inputRef}
                  value={draft}
                  onChange={(e) => {
                    setDraft(e.target.value);
                    if (conversationId && e.target.value) sendTyping(conversationId);
                  }}
                  onKeyDown={(e) => {
                    if (e.key === "Enter" && !e.shiftKey) {
                      e.preventDefault();
                      submit();
                    }
                  }}
                  rows={1}
                  maxLength={4000}
                  placeholder="اكتب رسالة… (Enter للإرسال، Shift+Enter لسطر جديد)"
                  aria-label="نص الرسالة"
                  className="max-h-32 min-h-11 flex-1 resize-none rounded-xl bg-surface-alt px-4 py-3 text-sm outline-none transition placeholder:text-faint focus:bg-surface focus:ring-2 focus:ring-primary/20"
                />
                <button type="submit" disabled={!draft.trim()} aria-label="إرسال"
                  className="grid size-11 shrink-0 place-items-center rounded-full bg-primary text-primary-fg shadow-card transition hover:scale-105 hover:bg-primary-hover disabled:scale-100 disabled:bg-surface-alt disabled:text-faint disabled:shadow-none">
                  <SendHorizontal className="size-4 rotate-180" />
                </button>
              </form>
            </>
          )}
        </div>

        {/* ===== التفاصيل ===== */}
        {showDetails && selected && (
          <aside className="animate-in hidden min-h-0 flex-col overflow-auto border-s border-line lg:flex">
            <div className="relative border-b border-line p-5 text-center">
              <button onClick={() => setShowDetails(false)} aria-label="إغلاق" className="absolute end-2 top-2 rounded p-1 text-faint hover:text-fg"><X className="size-4" /></button>
              <div className="mx-auto mb-3 w-fit"><Avatar name={selected.fullName} active size="lg" online={selectedOnline} /></div>
              <p className="font-bold">{selected.fullName}</p>
              <p className="text-xs text-muted">{selected.roles.map((r) => roleLabels[r] ?? r).join("، ")}</p>
              <p className={`mt-2 inline-flex items-center gap-1.5 rounded-full px-2.5 py-0.5 text-xs font-semibold ${selectedOnline ? "bg-success-soft text-success" : "bg-surface-alt text-muted"}`}>
                <span className={`size-1.5 rounded-full ${selectedOnline ? "bg-success" : "bg-faint"}`} />{selectedOnline ? "متصل الآن" : "غير متصل"}
              </p>
            </div>
            <dl className="space-y-2 p-4 text-xs">
              <div className="flex justify-between"><dt className="text-muted">الرسائل المحمّلة</dt><dd className="font-semibold">{thread.data?.items.length ?? 0}</dd></div>
              <div className="flex justify-between"><dt className="text-muted">آخر نشاط</dt><dd className="font-semibold">{selected.lastMessageAtUtc ? new Date(selected.lastMessageAtUtc).toLocaleString(LOCALE) : "—"}</dd></div>
            </dl>
          </aside>
        )}
      </div>

      <BroadcastComposer open={composerOpen} onClose={() => setComposerOpen(false)} contacts={contacts.data ?? []} />
    </section>
  );
}

function ConnectionBadge({ status }: { status: ReturnType<typeof useConnectionStatus> }) {
  if (status === "connected") return <span className="inline-flex items-center gap-1 rounded-full bg-success-soft px-2 py-0.5 text-[11px] font-semibold text-success"><Wifi className="size-3" /> لحظي</span>;
  if (status === "reconnecting") return <span className="inline-flex items-center gap-1 rounded-full bg-warning-soft px-2 py-0.5 text-[11px] font-semibold text-warning"><Wifi className="size-3 animate-pulse" /> يعيد الاتصال…</span>;
  return <span className="inline-flex items-center gap-1 rounded-full bg-surface-alt px-2 py-0.5 text-[11px] font-semibold text-muted"><WifiOff className="size-3" /> غير متصل</span>;
}

function ContactRow({ contact, active, index, onClick }: { contact: Contact; active: boolean; index: number; onClick: () => void }) {
  const online = useIsOnline(contact.userId);
  const typing = useTypingUser(contact.conversationId) !== null;
  const preview = contact.lastMessagePreview
    ? `${contact.lastMessageIsMine ? "أنت: " : ""}${contact.lastMessagePreview}`
    : contact.roles.map((r) => roleLabels[r] ?? r).join("، ");
  return (
    <li className="stagger" style={stagger(Math.min(index, 12))}>
      <button onClick={onClick} aria-current={active}
        className={`relative flex w-full items-center gap-3 border-b border-line/60 px-4 py-3 text-start transition ${active ? "bg-primary-soft" : "hover:bg-surface-alt"}`}>
        {active && <span className="absolute inset-y-2 start-0 w-1 rounded-e-full bg-primary" />}
        <Avatar name={contact.fullName} active={active} online={online} />
        <span className="min-w-0 flex-1">
          <span className="flex items-center justify-between gap-2">
            <span className={`truncate text-sm ${contact.unreadCount ? "font-bold" : "font-medium"}`}>{contact.fullName}</span>
            {contact.lastMessageAtUtc && (
              <span className={`shrink-0 text-[11px] ${contact.unreadCount ? "font-bold text-primary" : "text-faint"}`}>{timeOf(contact.lastMessageAtUtc)}</span>
            )}
          </span>
          <span className="mt-0.5 flex items-center justify-between gap-2">
            {typing ? (
              <span className="flex items-center gap-1.5 text-xs font-semibold text-success">يكتب الآن <TypingDots /></span>
            ) : (
              <span className="truncate text-xs text-muted">{preview}</span>
            )}
            {contact.unreadCount > 0 && (
              <span key={contact.unreadCount} className="animate-pop grid h-5 min-w-5 shrink-0 place-items-center rounded-full bg-primary px-1.5 text-[11px] font-bold text-primary-fg">{contact.unreadCount}</span>
            )}
          </span>
        </span>
      </button>
    </li>
  );
}

export function Avatar({ name, active, size = "md", online }: { name: string; active?: boolean; size?: "md" | "lg"; online?: boolean }) {
  return (
    <span className="relative shrink-0">
      <span className={`grid place-items-center rounded-full font-bold ${size === "lg" ? "size-16 text-lg" : "size-11 text-sm"} ${active ? "bg-primary text-primary-fg" : "bg-primary-soft text-primary"}`}>
        {initials(name)}
      </span>
      {online !== undefined && (
        <span className={`absolute bottom-0 end-0 rounded-full ring-2 ring-surface transition-colors ${size === "lg" ? "size-4" : "size-3"} ${online ? "bg-success" : "bg-line-strong"}`}
          aria-label={online ? "متصل" : "غير متصل"} />
      )}
    </span>
  );
}
