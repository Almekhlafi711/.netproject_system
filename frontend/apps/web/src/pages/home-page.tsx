import { lazy, Suspense, useEffect, useMemo, useState } from "react";
import { useAction } from "../lib/use-action";
import { useQuery } from "@tanstack/react-query";
import {
  Archive, ArrowLeft, Check, Clock, FilePlus2, FileClock, GitBranch, History, Home, Lock, Megaphone, MessagesSquare, ScrollText, ShieldAlert, ShieldCheck, Sparkles, Users, X,
} from "lucide-react";
import { can, Permissions } from "@smartrep/shared";
import { api } from "../lib/api";
import { useAuth } from "../lib/auth";
import { useOnlineUsers } from "../lib/realtime";
import { Card, StatCard } from "../components/ui/card";
import { AreaChart, DonutChart } from "../components/ui/charts";
import { Skeleton, stagger } from "../components/ui/motion";
import { useWorkspace } from "../workspace/workspace";
import { archiveApi, docTypeOf, formatDateTime } from "../features/archive/archive-api";
import { requestNewRecord, requestRecord } from "../features/archive/archive-screen";
import { initials, messagesApi, roleLabels } from "../features/messages/messages-api";
import { requestChat } from "../features/messages/messages-screen";
import { LOCALE } from "../lib/format";

// مساحة العمل حسب الدور تُحمَّل كسولاً (تستورد واجهات الوحدات)، فيبقى التحميل الأول للتطبيق خفيفاً
const RoleWorkspace = lazy(() => import("./role-workspace").then((m) => ({ default: m.RoleWorkspace })));
const RepDashboard = lazy(() => import("./rep-dashboard").then((m) => ({ default: m.RepDashboard })));

interface Page { totalCount: number }

const scopeNames: Record<string, string> = {
  None: "إداري (بلا بيانات تجارية)", Own: "بياناتك فقط", Team: "فريقك", Warehouse: "المستودع", Branch: "فرعك", Company: "الشركة كاملة",
};

// ألوان شرائح التوزيع: متناسقة مع هوية النظام وتعمل في الوضعين الفاتح والداكن
const chartColors = ["var(--sr-primary)", "var(--sr-section-comms)", "var(--sr-section-archive)", "var(--sr-accent)", "var(--sr-info)", "var(--sr-success)", "var(--sr-danger)", "var(--sr-warning)", "var(--sr-faint)"];

const ranges = [7, 14, 30] as const;

/**
 * لوحة البداية الحية:
 *  - ترحيب بالمستخدم، ومن زملائه متصل الآن، وإجراءات سريعة.
 *  - مؤشرات تعدّ تصاعدياً، مع منحنى اتجاه صغير.
 *  - رسم نشاط الأرشيف اليومي، وتوزيع المستندات حسب النوع (من الخادم ضمن نطاق المستخدم).
 *  - طلبات بانتظار مراجعتك تعتمدها أو ترفضها من مكانها، وآخر النشاط، وزملاؤك.
 * كل جزء يظهر فقط لمن يملك صلاحيته.
 */
export function HomePage() {
  const { user } = useAuth();
  const { open } = useWorkspace();
  const has = (p: string) => can(user, p);
  const [days, setDays] = useState<(typeof ranges)[number]>(14);
  const online = useOnlineUsers();

  const canArchive = has(Permissions.archive.read);
  const canMessage = has(Permissions.notifications.messages);
  const canReview = has(Permissions.archive.review);
  // أدوار العمل (ربحية، مبيعات، ميدان، اعتمادات، قناة، مخزون) تبدأ بـ«مساحة عملك»؛ مؤشرات الأرشيف ورسومه لها شاشتها
  // ولا تزاحم أرقام العمل هنا. أدوار الأرشيف والإدارة العامة تبقى ترى لوحة الأرشيف كاملة.
  const business = [
    Permissions.profitability.read, Permissions.sales.read, Permissions.field.trackingRead, Permissions.governance.approvalsDecide,
    Permissions.distribution.read, Permissions.inventory.loadingExecute, Permissions.inventory.transferExecute,
  ].some(has);

  const branches = useQuery({ queryKey: ["home", "branches"], queryFn: () => api.get<Page>("/api/v1/org/branches?pageSize=1"), enabled: has(Permissions.organization.read) });
  const unread = useQuery({ queryKey: ["notify", "unread"], queryFn: () => api.get<number>("/api/v1/notify/unread-count"), enabled: canMessage });
  const contacts = useQuery({ queryKey: ["notify", "contacts"], queryFn: messagesApi.contacts, enabled: canMessage, staleTime: 30_000 });
  const archiveStats = useQuery({ queryKey: ["archive", "stats"], queryFn: archiveApi.stats, enabled: canArchive });
  const insights = useQuery({ queryKey: ["archive", "insights", days], queryFn: () => archiveApi.insights(days), enabled: canArchive, placeholderData: (prev) => prev });
  const reviews = useQuery({ queryKey: ["archive", "requests", "Pending"], queryFn: () => archiveApi.requests("Pending"), enabled: canReview });

  const review = useAction({
    run: (v: { id: string; approve: boolean }) => archiveApi.review(v.id, v.approve),
    success: (_, v) => [v.approve ? "اعتُمد الطلب" : "رُفض الطلب", v.approve ? "طُبِّق التعديل كنسخة جديدة موثقة." : "بقي المستند على نسخته الحالية."],
    failure: "تعذر تنفيذ المراجعة",
    invalidate: [["archive"]],
  });

  const go = (screen: string, title: string) => open({ key: screen, screen, title });
  const openArchive = () => go("archive.records", "الأرشيف المركزي");

  const activity = useMemo(
    () => (insights.data?.activity ?? []).map((d) => ({ label: new Date(d.date).toLocaleDateString(LOCALE, { day: "numeric", month: "short" }), value: d.count })),
    [insights.data],
  );
  const byType = useMemo(
    () => (insights.data?.byType ?? []).filter((t) => t.count > 0).sort((a, b) => b.count - a.count).map((t) => ({ label: docTypeOf(t.type).label, value: t.count })),
    [insights.data],
  );
  const weekTotal = activity.slice(-7).reduce((s, d) => s + d.value, 0);
  const pending = (reviews.data?.items ?? []).filter((r) => r.canReview);
  const colleagues = useMemo(
    () => [...(contacts.data ?? [])].sort((a, b) => Number(online.has(b.userId)) - Number(online.has(a.userId)) || a.fullName.localeCompare(b.fullName, "ar")),
    [contacts.data, online],
  );
  const onlineColleagues = colleagues.filter((c) => online.has(c.userId));
  const recent = insights.data?.recent ?? [];
  const showReviews = canReview && (!business || pending.length > 0);
  const panels = [showReviews, canArchive, canMessage].filter(Boolean).length;

  let i = 0; // ترتيب الظهور المتدرج للبطاقات
  const stats = [
    canMessage && (
      <StatCard key="unread" className="stagger" style={stagger(i++)} label="رسائل غير مقروءة" value={unread.data ?? 0} hint="في محادثاتك وإعلاناتك" icon={<MessagesSquare className="size-5" />}
        tone={unread.data ? "danger" : "success"} onClick={() => go("comms.messages", "المحادثات")} />
    ),
    canArchive && (
      <StatCard key="archive" className="stagger" style={stagger(i++)} label="مستندات الأرشيف" value={archiveStats.data?.total ?? 0} hint={`${weekTotal} نسخة جديدة هذا الأسبوع`} icon={<Archive className="size-5" />}
        tone="info" spark={activity.map((d) => d.value)} onClick={openArchive} />
    ),
    canArchive && (
      <StatCard key="pending" className="stagger" style={stagger(i++)} label="طلبات تعديل معلقة" value={archiveStats.data?.pendingRequests ?? 0} hint={canReview ? `${pending.length} منها بانتظار مراجعتك` : "بانتظار المراجعة"} icon={<Clock className="size-5" />}
        tone="warning" onClick={() => go("archive.requests", "طلبات التعديل")} />
    ),
    canArchive && (
      <StatCard key="locked" className="stagger" style={stagger(i++)} label="سجلات مقفلة" value={archiveStats.data?.locked ?? 0} hint="قراءة فقط · لا تُحذف" icon={<Lock className="size-5" />} tone="danger" onClick={openArchive} />
    ),
    has(Permissions.organization.read) && (
      <StatCard key="branches" className="stagger" style={stagger(i++)} label="الفروع ضمن نطاقك" value={branches.data?.totalCount ?? 0} icon={<GitBranch className="size-5" />} onClick={() => go("org.branches", "الفروع")} />
    ),
  ].filter(Boolean);

  // المندوب الميداني يرى لوحة يومه المخصصة: إجراءات بنقرة ومؤشرات مقابل أهدافها وخطته وآخر مستنداته
  if (has(Permissions.field.execute) && has(Permissions.sales.invoiceCreate)) {
    return (
      <Suspense fallback={<div className="space-y-4">{[0, 1, 2].map((k) => <Skeleton key={k} className="h-32 !rounded-xl" />)}</div>}>
        <RepDashboard />
      </Suspense>
    );
  }

  return (
    <section className="space-y-5">
      {/* ===== الترحيب ===== */}
      <Hero
        name={user?.fullName ?? ""}
        scope={scopeNames[user?.scopeLevel ?? "None"] ?? ""}
        permissions={user?.permissions.length ?? 0}
        online={onlineColleagues}
        actions={
          <>
            {canMessage && <HeroAction icon={<MessagesSquare className="size-4" />} onClick={() => go("comms.messages", "المحادثات")}>محادثة</HeroAction>}
            {has(Permissions.archive.manage) && (
              <HeroAction icon={<FilePlus2 className="size-4" />} onClick={() => { openArchive(); requestNewRecord(); }}>أرشفة مستند</HeroAction>
            )}
            {has(Permissions.notifications.broadcast) && <HeroAction icon={<Megaphone className="size-4" />} onClick={() => go("comms.broadcasts", "الإعلانات")}>إعلان</HeroAction>}
          </>
        }
      />

      {/* ===== مساحة العمل حسب الدور: أرقام عمل المستخدم وما ينتظره ===== */}
      <Suspense fallback={<div className="grid grid-cols-2 gap-3 xl:grid-cols-4">{[0, 1, 2, 3].map((k) => <Skeleton key={k} className="h-[106px] !rounded-xl" />)}</div>}>
        <RoleWorkspace extra={business ? undefined : stats} />
      </Suspense>


      {/* ===== الرسوم البيانية ===== */}
      {canArchive && !business && (
        <div className="grid grid-cols-1 gap-4 xl:grid-cols-3">
          <Card className="stagger xl:col-span-2" style={stagger(i++)}>
            <div className="mb-2 flex flex-wrap items-center justify-between gap-3">
              <div>
                <h2 className="font-bold">نشاط الأرشيف</h2>
                <p className="text-xs text-muted">نسخ جديدة من المستندات يومياً (إنشاء، تعديل معتمد، تجاوز)</p>
              </div>
              <div role="radiogroup" aria-label="الفترة" className="flex rounded-lg bg-surface-alt p-1 text-xs">
                {ranges.map((r) => (
                  <button key={r} role="radio" aria-checked={days === r} onClick={() => setDays(r)}
                    className={`rounded-md px-3 py-1 font-semibold transition ${days === r ? "bg-surface text-primary shadow-card" : "text-muted hover:text-fg"}`}>
                    {r} يوماً
                  </button>
                ))}
              </div>
            </div>
            {insights.isPending ? <Skeleton className="h-[220px] w-full" /> : <AreaChart key={days} data={activity} color="var(--sr-section-archive)" />}
          </Card>

          <Card className="stagger" style={stagger(i++)}>
            <h2 className="font-bold">المستندات حسب النوع</h2>
            <p className="mb-4 text-xs text-muted">مرّر على أي شريحة لنسبتها</p>
            {insights.isPending ? (
              <div className="flex items-center gap-6"><Skeleton className="size-44 !rounded-full" /><div className="flex-1 space-y-2">{[0, 1, 2, 3].map((k) => <Skeleton key={k} className="h-4" />)}</div></div>
            ) : byType.length ? (
              <DonutChart data={byType} colors={chartColors} centerLabel="مستند" />
            ) : (
              <p className="py-12 text-center text-sm text-faint">لا مستندات بعد</p>
            )}
          </Card>
        </div>
      )}

      {/* ===== بانتظارك + النشاط + الزملاء (+ وصول سريع إن بقي مكان) ===== */}
      <div className="grid grid-cols-1 gap-4 lg:grid-cols-2 xl:grid-cols-[repeat(var(--cols),minmax(0,1fr))]" style={{ ["--cols" as string]: Math.min(3, panels + (panels < 3 && !business ? 1 : 0)) }}>
        {showReviews && (
          <Card className="stagger" style={stagger(i++)} padded={false}>
            <CardTitle icon={<FileClock className="size-4" />} tone="text-warning" title="بانتظار مراجعتك" count={pending.length}
              action={() => go("archive.requests", "طلبات التعديل")} />
            <ul className="max-h-80 divide-y divide-line overflow-auto">
              {reviews.isPending && <li className="space-y-2 p-4"><Skeleton className="h-4 w-2/3" /><Skeleton className="h-3 w-1/2" /></li>}
              {!reviews.isPending && pending.length === 0 && (
                <li className="flex flex-col items-center gap-2 px-6 py-10 text-center text-sm text-muted">
                  <span className="grid size-12 place-items-center rounded-full bg-success-soft text-success"><Check className="size-5" /></span>
                  لا طلبات بانتظارك. عمل رائع!
                </li>
              )}
              {pending.slice(0, 5).map((r, k) => (
                <li key={r.id} className="stagger px-4 py-3" style={stagger(k)}>
                  <div className="flex items-start justify-between gap-2">
                    <div className="min-w-0">
                      <p className="truncate text-sm font-semibold">{r.recordTitle}</p>
                      <p className="text-xs text-muted">{r.requestedByName} · {formatDateTime(r.requestedAtUtc)}</p>
                    </div>
                  </div>
                  <p className="mt-1.5 line-clamp-2 rounded-lg bg-surface-alt px-2.5 py-1.5 text-xs text-muted">«{r.reason}»</p>
                  <div className="mt-2 flex gap-2">
                    <button disabled={review.isPending} onClick={() => review.mutate({ id: r.id, approve: true })}
                      className="flex items-center gap-1 rounded-lg bg-success-soft px-3 py-1.5 text-xs font-bold text-success hover:bg-success hover:text-white disabled:opacity-50">
                      <Check className="size-3.5" /> اعتماد
                    </button>
                    <button disabled={review.isPending} onClick={() => review.mutate({ id: r.id, approve: false })}
                      className="flex items-center gap-1 rounded-lg bg-danger-soft px-3 py-1.5 text-xs font-bold text-danger hover:bg-danger hover:text-white disabled:opacity-50">
                      <X className="size-3.5" /> رفض
                    </button>
                  </div>
                </li>
              ))}
            </ul>
          </Card>
        )}

        {canArchive && (
          <Card className="stagger" style={stagger(i++)} padded={false}>
            <CardTitle icon={<History className="size-4" />} tone="text-[var(--sr-section-archive)]" title="آخر النشاط" action={openArchive} />
            <ol className="relative max-h-80 overflow-auto px-4 py-3">
              {insights.isPending && [0, 1, 2].map((k) => <li key={k} className="mb-4 space-y-2"><Skeleton className="h-3.5 w-2/3" /><Skeleton className="h-3 w-1/3" /></li>)}
              {!insights.isPending && recent.length === 0 && <li className="py-10 text-center text-sm text-faint">لا نشاط بعد</li>}
              {recent.slice(0, business ? 5 : undefined).map((v, k) => (
                <li key={`${v.recordId}-${v.version}`} className="stagger relative flex gap-3 pb-4 last:pb-0" style={stagger(k)}>
                  {/* خط الزمن */}
                  {k < (business ? Math.min(5, recent.length) : recent.length) - 1 && <span className="absolute start-[15px] top-8 h-[calc(100%-1.5rem)] w-px bg-line" aria-hidden />}
                  <span className={`z-[1] grid size-8 shrink-0 place-items-center rounded-full text-xs font-bold ring-4 ring-surface ${v.isOverride ? "bg-danger-soft text-danger" : v.version === 1 ? "bg-success-soft text-success" : "bg-info-soft text-info"}`}>
                    {v.isOverride ? <ShieldAlert className="size-4" /> : `v${v.version}`}
                  </span>
                  <button onClick={() => { openArchive(); requestRecord(v.recordId); }} className="min-w-0 flex-1 text-start">
                    <p className="truncate text-sm font-semibold hover:text-primary">{v.title}</p>
                    <p className="truncate text-xs text-muted">{v.version === 1 ? "أُنشئ" : v.isOverride ? "تجاوز إداري" : "نسخة جديدة"} · {v.byName}</p>
                    <p className="text-[11px] text-faint">{formatDateTime(v.atUtc)}</p>
                  </button>
                </li>
              ))}
            </ol>
          </Card>
        )}

        {canMessage && (
          <Card className="stagger" style={stagger(i++)} padded={false}>
            <CardTitle icon={<Users className="size-4" />} tone="text-[var(--sr-section-comms)]" title="زملاؤك"
              badge={onlineColleagues.length ? `${onlineColleagues.length} متصل` : undefined} action={() => go("comms.messages", "المحادثات")} />
            <ul className="max-h-80 overflow-auto py-1">
              {contacts.isPending && [0, 1, 2].map((k) => <li key={k} className="flex items-center gap-3 px-4 py-2"><Skeleton className="size-9 !rounded-full" /><Skeleton className="h-3.5 flex-1" /></li>)}
              {colleagues.slice(0, business ? 6 : 8).map((c, k) => {
                const isOnline = online.has(c.userId);
                return (
                  <li key={c.userId} className="stagger" style={stagger(k)}>
                    <button onClick={() => { go("comms.messages", "المحادثات"); requestChat(c.userId); }}
                      className="group flex w-full items-center gap-3 px-4 py-2 text-start transition hover:bg-surface-alt">
                      <span className="relative">
                        <span className="grid size-9 place-items-center rounded-full bg-primary-soft text-xs font-bold text-primary">{initials(c.fullName)}</span>
                        <span className={`absolute bottom-0 end-0 size-2.5 rounded-full ring-2 ring-surface ${isOnline ? "bg-success" : "bg-line-strong"}`} />
                      </span>
                      <span className="min-w-0 flex-1">
                        <span className="block truncate text-sm font-medium">{c.fullName}</span>
                        <span className={`block text-[11px] ${isOnline ? "text-success" : "text-faint"}`}>{isOnline ? "متصل الآن" : c.roles.map((r) => roleLabels[r] ?? r).join("، ")}</span>
                      </span>
                      <MessagesSquare className="size-4 text-faint opacity-0 transition group-hover:opacity-100" />
                    </button>
                  </li>
                );
              })}
            </ul>
          </Card>
        )}

        {panels < 3 && !business && (
          <Card className="stagger" style={stagger(i++)} padded={false}>
            <CardTitle icon={<Sparkles className="size-4" />} tone="text-accent" title="وصول سريع" />
            <div className="grid gap-2 p-3">
              {has(Permissions.notifications.broadcast) && <QuickLink icon={<Megaphone className="size-4" />} title="إرسال إعلان" desc="لفريقك أو فرعك حسب نطاقك" onClick={() => go("comms.broadcasts", "الإعلانات")} />}
              {has(Permissions.governance.auditRead) && <QuickLink icon={<ScrollText className="size-4" />} title="سجل التدقيق" desc="من غيّر ماذا ومتى" onClick={() => go("admin.audit", "سجل التدقيق")} />}
              {has(Permissions.organization.read) && <QuickLink icon={<GitBranch className="size-4" />} title="الهيكل التنظيمي" desc="الفروع والمناطق والفرق" onClick={() => go("org.branches", "الفروع")} />}
              {canArchive && <QuickLink icon={<Archive className="size-4" />} title="الأرشيف المركزي" desc="مستندات موثقة بنسخ لا تُحذف" onClick={openArchive} />}
            </div>
          </Card>
        )}
      </div>

      {/* ===== اختصارات لوحة المفاتيح ===== */}
      <div className="stagger flex flex-wrap items-center gap-x-5 gap-y-2 rounded-xl bg-surface px-4 py-3 text-xs text-muted shadow-card ring-1 ring-line" style={stagger(i++)}>
        <span className="flex items-center gap-1.5 font-bold text-fg"><Sparkles className="size-4 text-accent" /> اعمل أسرع:</span>
        {[["Ctrl K", "انتقال لأي شاشة أو إجراء"], ["F2", "جديد"], ["F3", "بحث"], ["Alt W", "إغلاق التبويب"], ["Alt ←/→", "التنقل بين التبويبات"]].map(([k, v]) => (
          <span key={k} className="flex items-center gap-1.5">
            <kbd className="rounded-md bg-surface-alt px-1.5 py-0.5 font-sans text-[11px] text-fg ring-1 ring-line" dir="ltr">{k}</kbd>{v}
          </span>
        ))}
      </div>
    </section>
  );
}

// ---------------------------------------------------------------------------

function Hero({ name, scope, permissions, online, actions }: {
  name: string; scope: string; permissions: number; online: { userId: string; fullName: string }[]; actions: React.ReactNode;
}) {
  const now = useNow();
  const hour = now.getHours();
  const greeting = hour < 12 ? "صباح الخير" : "مساء الخير";

  // ترويسة على خلفية الصفحة بنفس ترتيب كل الشاشات: مسار، عنوان ووصف، وفي الجهة المقابلة الإجراءات ومن المتصل الآن
  return (
    <header className="animate-in space-y-2.5">
      <nav aria-label="مسار التنقل" className="flex items-center gap-1.5 text-[13px] text-faint">
        <Home className="size-3.5" aria-hidden /><span className="font-medium text-fg">الرئيسية</span>
      </nav>
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div className="min-w-0">
          <h1 className="text-xl font-bold leading-tight sm:text-[1.625rem]">{greeting}، {name}</h1>
          <p className="mt-1 flex flex-wrap items-center gap-x-2 text-sm text-muted">
            <span>{now.toLocaleDateString(LOCALE, { weekday: "long", day: "numeric", month: "long", year: "numeric" })} · <span className="tabular-nums">{now.toLocaleTimeString(LOCALE, { hour: "2-digit", minute: "2-digit" })}</span></span>
            <span className="flex items-center gap-1"><ShieldCheck className="size-3.5 text-primary" /> نطاق بياناتك: {scope} · {permissions} صلاحية</span>
          </p>
        </div>
        <div className="flex flex-wrap items-center gap-2">
          {online.length > 0 && (
            <div className="flex h-9 items-center gap-2 rounded-lg bg-surface px-2.5 ring-1 ring-line" title={online.map((c) => c.fullName).join("، ")}>
              <span className="animate-live size-2 rounded-full bg-success" />
              <span className="text-xs text-muted">متصلون</span>
              <div className="flex -space-x-1.5">
                {online.slice(0, 4).map((c) => (
                  <span key={c.userId} className="grid size-6 place-items-center rounded-full bg-primary-soft text-[10px] font-bold text-primary ring-2 ring-surface">{initials(c.fullName)}</span>
                ))}
                {online.length > 4 && <span className="grid size-6 place-items-center rounded-full bg-surface-alt text-[10px] font-bold ring-2 ring-surface">+{online.length - 4}</span>}
              </div>
            </div>
          )}
          {actions}
        </div>
      </div>
    </header>
  );
}

function QuickLink({ icon, title, desc, onClick }: { icon: React.ReactNode; title: string; desc: string; onClick: () => void }) {
  return (
    <button onClick={onClick} className="group flex items-center gap-3 rounded-xl p-2.5 text-start ring-1 ring-line transition hover:bg-surface-alt hover:ring-primary/30">
      <span className="grid size-9 place-items-center rounded-lg bg-primary-soft text-primary">{icon}</span>
      <span className="min-w-0 flex-1">
        <span className="block text-sm font-semibold">{title}</span>
        <span className="block truncate text-xs text-muted">{desc}</span>
      </span>
      <ArrowLeft className="size-4 text-faint transition group-hover:-translate-x-1 group-hover:text-primary" />
    </button>
  );
}

function HeroAction({ icon, children, onClick }: { icon: React.ReactNode; children: React.ReactNode; onClick: () => void }) {
  return (
    <button onClick={onClick} className="flex h-9 items-center gap-2 rounded-lg bg-surface px-3.5 text-sm font-semibold text-fg ring-1 ring-line-strong transition hover:bg-surface-alt">
      {icon}
      {children}
    </button>
  );
}

function CardTitle({ icon, tone, title, count, badge, action }: { icon: React.ReactNode; tone: string; title: string; count?: number; badge?: string; action?: () => void }) {
  return (
    <div className="flex items-center justify-between border-b border-line px-5 py-3.5">
      <h2 className="flex items-center gap-2 text-base font-semibold">
        <span className={tone}>{icon}</span>
        {title}
        {!!count && <span key={count} className="animate-pop rounded-full bg-warning-soft px-2 text-xs text-warning">{count}</span>}
        {badge && <span className="rounded-full bg-success-soft px-2 text-xs font-semibold text-success">{badge}</span>}
      </h2>
      {action && (
        <button onClick={action} className="group flex items-center gap-1 text-xs text-muted hover:text-primary">
          عرض الكل <ArrowLeft className="size-3.5 transition group-hover:-translate-x-0.5" />
        </button>
      )}
    </div>
  );
}

/** الوقت الحالي، يتحدث كل 30 ثانية (لساعة الترحيب). */
function useNow() {
  const [now, setNow] = useState(() => new Date());
  useEffect(() => {
    const t = setInterval(() => setNow(new Date()), 30_000);
    return () => clearInterval(t);
  }, []);
  return now;
}
