import { Suspense, useEffect, useState } from "react";
import { useNavigate } from "@tanstack/react-router";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { LogOut, Menu, MessagesSquare, Monitor, Moon, PanelRightClose, PanelRightOpen, Search, Settings, Sun } from "lucide-react";
import { can, Permissions } from "@smartrep/shared";
import { api, setSession } from "../lib/api";
import { useAuth } from "../lib/auth";
import { onIncomingMessage, onSessionChanged, playChime, startRealtime, useConnectionStatus } from "../lib/realtime";
import { alertTab, onIncomingAlert } from "../lib/alerts";
import { messagesApi } from "../features/messages/messages-api";
import { requestChat } from "../features/messages/messages-screen";
import { toast } from "./ui/toast";
import { Skeleton } from "./ui/motion";
import { NotificationsMenu } from "./notifications-menu";
import { useTheme } from "../lib/theme";
import { filterNavigation, flattenScreens, navigation } from "../workspace/navigation";
import { screens } from "../workspace/screens";
import { Shortcuts, useShortcut } from "../workspace/shortcuts";
import { WorkspaceProvider, useWorkspace, type Tab } from "../workspace/workspace";
import { CommandPalette, openCommandPalette } from "./command-palette";
import { initials as initialsOf } from "../features/messages/messages-api";
import { NavTree } from "./nav-tree";
import { OfflineBanner } from "./offline-banner";
import { TabBar } from "./tab-bar";

const HOME_TAB: Tab = { key: "home", screen: "home", title: "الرئيسية" };

const roleNames: Record<string, string> = {
  SalesRep: "مندوب المبيعات",
  FieldSupervisor: "المشرف الميداني",
  SalesManager: "مدير المبيعات",
  FinanceManager: "المدير المالي",
  WarehouseKeeper: "أمين المستودع",
  GeneralManager: "المدير العام",
  SystemAdmin: "مسؤول النظام",
  ItAdmin: "مسؤول التقنية",
};

/**
 * الإطار العام بعد الدخول:
 *  - رأس داكن: الهوية، البحث الشامل (Ctrl+K)، عدّاد الرسائل غير المقروءة، المظهر، المستخدم.
 *  - شريط وحدات: اختصار لكل نظام بلونه.
 *  - قائمة جانبية شجرية قابلة للطي إلى أيقونات.
 *  - مساحة عمل بتبويبات تحتفظ بحالة كل شاشة (أسلوب أونكس).
 */
export function AppShell() {
  return (
    <WorkspaceProvider home={HOME_TAB}>
      <Shell />
      <CommandPalette />
    </WorkspaceProvider>
  );
}

function Shell() {
  const { user, logout } = useAuth();
  const navigate = useNavigate();
  const { tabs, activeKey, close, nextTab, open } = useWorkspace();
  const { choice, cycle } = useTheme();
  const [collapsed, setCollapsed] = useState(false);
  const [menuOpen, setMenuOpen] = useState(false);

  useShortcut(Shortcuts.closeTab, () => activeKey && activeKey !== HOME_TAB.key && close(activeKey));
  useShortcut(Shortcuts.nextTab, () => nextTab(1));
  useShortcut(Shortcuts.prevTab, () => nextTab(-1));

  // كلمة مرور مؤقتة عيّنها المسؤول: نفتح الإعدادات مباشرة ليغيّرها المستخدم أولاً
  const mustChange = !!user?.mustChangePassword;
  useEffect(() => {
    if (mustChange) open({ key: "settings", screen: "settings", title: "الإعدادات" });
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [mustChange]);

  const canMessage = can(user, Permissions.notifications.messages);
  const queryClient = useQueryClient();
  const status = useConnectionStatus();
  const [pulse, setPulse] = useState(0);

  // عدّاد الرسائل غير المقروءة: يتحدث لحظياً مع كل رسالة عبر SignalR، والتحديث الدوري احتياطي فقط
  const unread = useQuery({
    queryKey: ["notify", "unread"],
    queryFn: () => api.get<number>("/api/v1/notify/unread-count"),
    enabled: canMessage,
    refetchInterval: 120_000,
  });

  // الاتصال اللحظي يبدأ مع الدخول وينتهي مع الخروج — لكل مستخدم (الإشعارات وتحديث الصلاحيات للجميع، لا لمن يراسل فقط)
  const userId = user?.id;
  useEffect(() => {
    if (!userId) return;
    return startRealtime(queryClient, userId);
  }, [userId, queryClient]);

  // تغيّرت صلاحياتي أو فريقي في الخادم: جلسة جديدة فوراً (القوائم والأزرار تتبعها)، أو خروج إن أُوقف الحساب
  useEffect(
    () =>
      onSessionChanged(async (reason) => {
        const renewed = await api.refreshSession();
        if (!renewed) {
          setSession(null);
          return;
        }
        void queryClient.invalidateQueries();
        if (reason === "team") toast.info("تغيّر فريقك", "أصبحت ضمن فريق جديد؛ تحدّثت بياناتك ونطاقك.");
        else toast.info("تحدّثت صلاحياتك", "عدّل المسؤول صلاحياتك؛ القوائم والأزرار تعكس صلاحياتك الجديدة الآن.");
      }),
    [queryClient],
  );

  // شاشة سُحبت صلاحيتها وهي مفتوحة: يُغلق تبويبها بدل أن تبقى تعرض أخطاء الرفض
  const permissionsKey = user?.permissions.join(",") ?? "";
  useEffect(() => {
    if (!user) return;
    const allowed = new Set(flattenScreens(filterNavigation(navigation, (p) => can(user, p))).map((n) => n.screen));
    const guarded = new Set(flattenScreens(navigation).map((n) => n.screen));
    tabs.filter((t) => guarded.has(t.screen) && !allowed.has(t.screen)).forEach((t) => close(t.key));
    // مقصود: يُفحص عند تغيّر الصلاحيات فقط، لا مع كل فتح أو إغلاق تبويب
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [permissionsKey]);

  // إشعار حدث (طلب اعتماد، قرار، تصعيد): صوت + هزّة الجرس + إشعار منبثق بزر يفتح الشاشة المعنية
  useEffect(
    () =>
      onIncomingAlert((a) => {
        setPulse((p) => p + 1);
        playChime();
        const tab = alertTab(a);
        if (tab) toast.info(a.title, a.body, { label: "فتح", run: () => open(tab) });
        else (a.level === "Critical" ? toast.warning : a.level === "Success" ? toast.success : toast.info)(a.title, a.body);
      }),
    [open],
  );

  // رسالة واردة في محادثة غير مفتوحة أمام المستخدم: صوت خفيف + إشعار منبثق + هزّة الجرس
  useEffect(
    () =>
      onIncomingMessage((m) => {
        setPulse((p) => p + 1);
        playChime();
        void queryClient
          .fetchQuery({ queryKey: ["notify", "broadcasts"], queryFn: messagesApi.broadcasts, staleTime: 3_000 })
          .then((broadcasts) => {
            const broadcast = broadcasts.find((b) => b.conversationId === m.conversationId);
            if (broadcast) {
              toast.message(`إعلان من ${m.senderName}`, broadcast.subject, {
                label: "عرض الإعلان",
                run: () => open({ key: "comms.broadcasts", screen: "comms.broadcasts", title: "الإعلانات" }),
              });
            } else {
              toast.message(m.senderName, m.body, {
                label: "فتح المحادثة",
                run: () => {
                  open({ key: "comms.messages", screen: "comms.messages", title: "المحادثات" });
                  requestChat(m.senderId);
                },
              });
            }
          })
          .catch(() => undefined);
      }),
    [queryClient, open],
  );

  // الهاتف: القائمة درج منزلق يُغلق باختيار شاشة أو بالضغط خارجه؛ الشاشات العريضة: طي/توسيع
  const [drawerOpen, setDrawerOpen] = useState(false);
  const toggleMenu = () => (window.matchMedia("(min-width: 768px)").matches ? setCollapsed((v) => !v) : setDrawerOpen((v) => !v));
  useEffect(() => setDrawerOpen(false), [activeKey]);

  const onLogout = async () => {
    await logout();
    await navigate({ to: "/login", search: { redirect: undefined } });
  };

  const initials = initialsOf(user?.fullName ?? "?");
  const ThemeIcon = choice === "dark" ? Moon : choice === "light" ? Sun : Monitor;
  const themeLabel = choice === "dark" ? "داكن" : choice === "light" ? "فاتح" : "حسب النظام";

  return (
    <div className="flex h-full flex-col">
      {/* ===== الرأس ===== */}
      <header className="relative z-30 flex h-14 shrink-0 items-center gap-3 bg-header px-3 text-white shadow-[0_1px_3px_rgb(18_54_92/0.2)] sm:px-4">
        <button onClick={toggleMenu} aria-label="القائمة" aria-expanded={drawerOpen || !collapsed} className="grid size-9 place-items-center rounded-md text-white/85 hover:bg-white/10 hover:text-white">
          <Menu className="size-5" />
        </button>

        <div className="flex min-w-0 items-center gap-2.5 md:w-[216px]">
          <span className="grid size-8 shrink-0 place-items-center rounded-md bg-white/10 text-sm font-black text-accent ring-1 ring-white/20">S</span>
          <div className="hidden min-w-0 leading-tight sm:block">
            <div className="truncate text-base font-bold">SmartRep</div>
            <div className="truncate text-xs text-white/65">إدارة وتتبع المناديب وتحليل الربحية</div>
          </div>
        </div>

        <span className="hidden h-6 w-px bg-white/20 md:block" aria-hidden />

        <button
          onClick={openCommandPalette}
          className="hidden h-9 w-full max-w-[380px] items-center gap-2.5 rounded-lg border border-white/15 bg-white/10 px-3 text-start text-sm text-white/60 transition hover:bg-white/15 md:flex"
        >
          <Search className="size-4" aria-hidden />
          <span className="flex-1">بحث شامل: شاشة، مستند، مستخدم…</span>
          <kbd className="rounded border border-white/25 px-1.5 font-sans text-[10px] text-white/55">Ctrl K</kbd>
        </button>

        <div className="ms-auto flex items-center gap-1">
          {canMessage && (
            <HeaderIcon
              label="المراسلات"
              count={unread.data ?? 0}
              onClick={() => open({ key: "comms.messages", screen: "comms.messages", title: "المحادثات" })}
            >
              <MessagesSquare className="size-5" />
            </HeaderIcon>
          )}
          <NotificationsMenu pulse={pulse} />
          <HeaderIcon label={`المظهر: ${themeLabel}`} onClick={cycle}>
            <ThemeIcon className="size-5" />
          </HeaderIcon>

          <div className="relative ms-1 border-s border-white/15 ps-2">
            <button onClick={() => setMenuOpen((v) => !v)} aria-haspopup="menu" aria-expanded={menuOpen} className="flex items-center gap-2 rounded-md px-1.5 py-1 hover:bg-white/10">
              <div className="hidden text-end leading-tight sm:block">
                <div className="text-[13px] font-semibold">{user?.fullName}</div>
                <div className="text-[10px] text-white/60">{user?.roles.map((r) => roleNames[r] ?? r).join("، ")}</div>
              </div>
              <span className="relative">
                <span className="grid size-8 place-items-center rounded-full bg-accent text-xs font-bold text-header">{initials}</span>
                {canMessage && <ConnectionDot status={status} />}
              </span>
            </button>
            {menuOpen && (
              <div role="menu" className="animate-in absolute end-0 top-11 z-50 w-56 rounded-xl bg-surface p-1.5 text-fg shadow-pop ring-1 ring-line" onMouseLeave={() => setMenuOpen(false)}>
                <div className="px-3 py-2 text-xs text-muted">مسجل الدخول باسم <b dir="ltr" className="text-fg">{user?.userName}</b></div>
                {canMessage && (
                  <div className="mx-1 mb-1 flex items-center gap-2 rounded-lg bg-surface-alt px-3 py-2 text-xs">
                    <span className={`size-2 rounded-full ${status === "connected" ? "bg-success" : status === "reconnecting" ? "bg-warning" : "bg-faint"}`} />
                    {status === "connected" ? "متصل لحظياً بالخادم" : status === "reconnecting" ? "يعيد الاتصال…" : "غير متصل لحظياً"}
                  </div>
                )}
                <button role="menuitem" onClick={() => { setMenuOpen(false); open({ key: "settings", screen: "settings", title: "الإعدادات" }); }} className="flex w-full items-center gap-2 rounded-lg px-3 py-2 text-sm hover:bg-surface-alt">
                  <Settings className="size-4" /> الإعدادات وكلمة المرور
                </button>
                <button role="menuitem" onClick={() => { cycle(); }} className="flex w-full items-center gap-2 rounded-lg px-3 py-2 text-sm hover:bg-surface-alt">
                  <ThemeIcon className="size-4" /> المظهر: {themeLabel}
                </button>
                <button role="menuitem" onClick={onLogout} className="flex w-full items-center gap-2 rounded-lg px-3 py-2 text-sm text-danger hover:bg-danger-soft">
                  <LogOut className="size-4" /> تسجيل الخروج
                </button>
              </div>
            )}
          </div>
        </div>
      </header>
      <OfflineBanner />

      <div className="flex min-h-0 flex-1">
        {/* ===== القائمة الجانبية ===== */}
        {/* الشاشات العريضة: عمود ثابت 264px (أو 68px مطوياً). الهاتف: درج منزلق فوق المحتوى */}
        {drawerOpen && <div className="fixed inset-0 top-14 z-20 bg-[rgb(15_30_48/0.4)] md:hidden" onClick={() => setDrawerOpen(false)} aria-hidden />}
        <aside
          className={`fixed bottom-0 top-14 start-0 z-20 flex w-[264px] shrink-0 flex-col border-e border-line bg-surface shadow-pop transition-transform duration-200 md:static md:z-auto md:translate-x-0 md:shadow-none md:transition-[width] ${
            drawerOpen ? "translate-x-0" : "translate-x-full"
          } ${collapsed ? "md:w-[68px]" : "md:w-[264px]"}`}
        >
          <NavTree collapsed={collapsed && !drawerOpen} />
          <div className="border-t border-line p-2">
            <button
              onClick={() => (drawerOpen ? setDrawerOpen(false) : setCollapsed((v) => !v))}
              className={`flex w-full items-center gap-3 rounded-md px-3 py-2 text-[13px] text-muted hover:bg-surface-alt hover:text-fg ${collapsed && !drawerOpen ? "justify-center px-0" : ""}`}
              aria-label={collapsed ? "توسيع القائمة" : "طي القائمة"}
            >
              {collapsed && !drawerOpen ? <PanelRightOpen className="size-4" /> : <><PanelRightClose className="size-4" /> طي القائمة</>}
            </button>
          </div>
        </aside>

        {/* ===== مساحة العمل ===== */}
        <div className="flex min-w-0 flex-1 flex-col">
          <TabBar />
          <div className="min-h-0 flex-1 overflow-auto">
            {/* كل التبويبات مركّبة؛ غير النشطة مخفية فقط، فتحتفظ بحالتها (فلتر، نموذج غير محفوظ…) */}
            {tabs.map((tab) => {
              const Screen = screens[tab.screen];
              return (
                <div key={tab.key} hidden={tab.key !== activeKey} className={`mx-auto h-full max-w-[1600px] p-3 sm:p-5 xl:px-8 ${tab.key === activeKey ? "tab-enter" : ""}`}>
                  {Screen
                    ? <Suspense fallback={<ScreenLoading />}><Screen params={tab.params} /></Suspense>
                    : <p className="text-muted">الشاشة غير متاحة.</p>}
                </div>
              );
            })}
          </div>
        </div>
      </div>
    </div>
  );
}

/** هيكل مؤقت أثناء تنزيل كود الشاشة أول مرة (بنفس شكل الصفحات فلا تقفز). */
function ScreenLoading() {
  return (
    <div className="space-y-5" aria-busy="true" aria-label="جارٍ تحميل الشاشة">
      <Skeleton className="h-14 w-72 !rounded-xl" />
      <div className="grid grid-cols-2 gap-3 lg:grid-cols-4">{[0, 1, 2, 3].map((k) => <Skeleton key={k} className="h-24 !rounded-xl" />)}</div>
      <Skeleton className="h-80 !rounded-xl" />
    </div>
  );
}

function ConnectionDot({ status }: { status: ReturnType<typeof useConnectionStatus> }) {
  const tone = status === "connected" ? "bg-success animate-live" : status === "reconnecting" ? "bg-warning animate-pulse" : "bg-white/40";
  const label = status === "connected" ? "متصل لحظياً" : status === "reconnecting" ? "يعيد الاتصال" : "غير متصل";
  return <span title={label} aria-label={label} className={`absolute -bottom-0.5 -end-0.5 size-3 rounded-full ring-2 ring-header ${tone}`} />;
}

function HeaderIcon({ label, count, onClick, children }: { label: string; count?: number; onClick?: () => void; children: React.ReactNode }) {
  return (
    <button onClick={onClick} aria-label={count ? `${label}: ${count}` : label} title={label} className="relative grid size-9 place-items-center rounded-md text-white/85 transition hover:bg-white/10 hover:text-white">
      {children}
      {!!count && (
        <span key={count} className="animate-pop absolute end-0.5 top-0.5 grid h-4 min-w-4 place-items-center rounded-full bg-[#e5484d] px-1 text-[10px] font-bold text-white ring-[1.5px] ring-header">
          {count > 99 ? "99+" : count}
        </span>
      )}
    </button>
  );
}
