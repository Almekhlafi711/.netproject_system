import type { ReactNode } from "react";
import { useQuery } from "@tanstack/react-query";
import {
  AlarmClock, AlertOctagon, AlertTriangle, ArrowLeft, Banknote, Boxes, Footprints, Handshake, Inbox, MapPinned, Navigation, NotebookPen, PackageOpen, ReceiptText, Scale,
  ScanSearch, ShoppingCart, TrendingUp, Trophy, Truck, UserCog, UserRoundCog, Users, Wallet,
} from "lucide-react";
import { can, Permissions } from "@smartrep/shared";
import { useAuth } from "../lib/auth";
import { fmtNumber, toIso, fmtMoney, fmtCompact } from "../lib/format";
import { api } from "../lib/api";
import { StatCard } from "../components/ui/card";
import { Skeleton, stagger } from "../components/ui/motion";
import { useWorkspace } from "../workspace/workspace";
import { salesApi } from "../features/sales/sales-api";
import { fieldApi } from "../features/field/field-api";
import { inventoryApi } from "../features/inventory/inventory-api";
import { approvalsApi } from "../features/governance/approvals-api";
import { profitApi } from "../features/profitability/profit-api";
import { staffingApi } from "../features/admin/identity-api";
import { notesApi } from "../features/notes/notes-api";
import { distributionApi } from "../features/distribution/distribution-api";


interface Attention { key: string; tone: "danger" | "warning" | "info"; icon: ReactNode; title: string; detail: string; open: () => void }

/**
 * «مساحة عملك»: أول ما يراه كل مستخدم هو أرقام عمله هو وما ينتظره، بحسب صلاحياته لا بحسب اسم دوره:
 * المندوب يومه ونقده، والمشرف فريقه في الميدان واعتماداته، ومدير المبيعات ربحية فرعه وتوزيع فرقه،
 * والمالي صافي الربح والذمم والإنذارات، وأمين المستودع طلباته، والمسؤول مستخدميه. كل رقم يفتح شاشته بنقرة.
 * extra: بطاقات عامة تضيفها الصفحة الرئيسية للأدوار غير التجارية في الشبكة نفسها.
 */
export function RoleWorkspace({ extra = [] }: { extra?: ReactNode[] }) {
  const { user } = useAuth();
  const { open } = useWorkspace();
  const has = (p: string) => can(user, p);
  const go = (screen: string, title: string, params?: Record<string, string>) => open({ key: params ? `${screen}:${JSON.stringify(params)}` : screen, screen, title, params });

  const isRep = has(Permissions.field.execute) && has(Permissions.sales.invoiceCreate);
  const canDecide = has(Permissions.governance.approvalsDecide);
  const canTrack = has(Permissions.field.trackingRead);
  const canSales = has(Permissions.sales.read) && !isRep;
  const canProfit = has(Permissions.profitability.read);
  const canAlerts = has(Permissions.profitability.alertsReceive);
  const canStaff = has(Permissions.organization.teamsAssign);
  const canStock = has(Permissions.inventory.loadingExecute) || has(Permissions.inventory.transferExecute);
  const canUsers = has(Permissions.identity.usersRead);
  const canNotes = has(Permissions.notifications.notesRead);
  const canDist = has(Permissions.distribution.read);

  const month = { from: toIso(new Date(Date.now() - 29 * 864e5)), to: toIso(new Date()) };
  const myDay = useQuery({ queryKey: ["home", "my-day"], queryFn: salesApi.myDay, enabled: isRep, refetchInterval: 60_000 });
  const approvals = useQuery({ queryKey: ["gov", "approvals", "stats"], queryFn: approvalsApi.stats, enabled: canDecide, refetchInterval: 60_000 });
  const live = useQuery({ queryKey: ["home", "live"], queryFn: fieldApi.live, enabled: canTrack, refetchInterval: 60_000 });
  const sales = useQuery({ queryKey: ["sales", "overview", "home"], queryFn: () => salesApi.overview(month.from, month.to), enabled: canSales });
  const profit = useQuery({ queryKey: ["profit", "overview", month], queryFn: () => profitApi.overview(month), enabled: canProfit });
  const alerts = useQuery({ queryKey: ["profit", "alerts", "open"], queryFn: () => profitApi.alerts(true), enabled: canAlerts });
  const staffing = useQuery({ queryKey: ["staffing", "board", undefined], queryFn: () => staffingApi.board(), enabled: canStaff });
  const stock = useQuery({ queryKey: ["inventory", "overview"], queryFn: inventoryApi.overview, enabled: canStock });
  const myNotes = useQuery({ queryKey: ["notes", "mine"], queryFn: () => notesApi.mine(), enabled: has(Permissions.field.execute) });
  const noteSummary = useQuery({ queryKey: ["notes", "summary"], queryFn: notesApi.summary, enabled: canNotes });
  const integrity = useQuery({ queryKey: ["profit", "integrity", "default"], queryFn: () => profitApi.integrity(), enabled: canProfit && (canNotes || canAlerts) });
  const channel = useQuery({ queryKey: ["dist", "overview", "home"], queryFn: () => distributionApi.overview(), enabled: canDist });
  const users = useQuery({
    queryKey: ["identity", "users", "home"], enabled: canUsers,
    queryFn: () => api.get<{ items: { isActive: boolean; isLockedOut: boolean; mustChangePassword: boolean }[]; totalCount: number }>("/api/v1/identity/users?pageSize=200"),
  });

  let i = 0;
  const cards: ReactNode[] = [];
  // بطاقة هيكلية مكان كل مؤشر قيد التحميل، فلا تقفز البطاقات عند وصول البيانات
  const loading = (q: { isPending: boolean; fetchStatus: string }, key: string, n = 1) => {
    if (q.isPending && q.fetchStatus !== "idle") for (let k = 0; k < n; k++) cards.push(<Skeleton key={`${key}-${k}`} className="h-[106px] !rounded-xl" />);
  };
  if (isRep) loading(myDay, "my-day", 4);
  if (canProfit) loading(profit, "profit");
  if (canSales) loading(sales, "sales", 2);
  if (canTrack) loading(live, "live");
  if (canDecide) loading(approvals, "approvals");
  if (isRep && myDay.data) {
    const d = myDay.data;
    cards.push(
      <StatCard key="my-sales" className="stagger" style={stagger(i++)} label="مبيعاتي اليوم" value={fmtMoney(d.sales)} hint={`${d.invoices} فاتورة · نقدي ${fmtCompact(d.cashSales)}`} icon={<ShoppingCart className="size-5" />} onClick={() => go("sales.pos", "نقطة البيع")} />,
      <StatCard key="my-collected" className="stagger" style={stagger(i++)} label="تحصيلي اليوم" value={fmtMoney(d.collected)} tone="success" icon={<Banknote className="size-5" />} onClick={() => go("sales.collections", "التحصيل")} />,
      <StatCard key="my-cash" className="stagger" style={stagger(i++)} label="النقد في يدي" value={fmtMoney(d.cashInHand)} hint="يُسلَّم في الإغلاق اليومي" tone="warning" icon={<Wallet className="size-5" />} onClick={() => go("field.closing", "الإغلاق اليومي")} />,
      <StatCard key="my-trip" className="stagger" style={stagger(i++)} label="رحلتي" value={d.hasOpenTrip ? (d.visitCustomerName ? "في زيارة" : "مفتوحة") : "لم تبدأ"} hint={d.visitCustomerName ?? "ابدأ رحلتك من «رحلتي اليوم»"} tone={d.hasOpenTrip ? "info" : "danger"} icon={<Navigation className="size-5" />} onClick={() => go("field.my", "رحلتي اليوم")} />,
    );
  }
  if (canProfit && profit.data) {
    const s = profit.data.statement;
    cards.push(
      <StatCard key="profit" className="stagger" style={stagger(i++)} label="صافي الربح (30 يوماً)" value={fmtCompact(s.netProfit)} hint={`هامش ${fmtNumber(s.netMargin, 1)}% · تكاليف تشغيلية ${fmtCompact(s.costToServe)}`} tone={s.netProfit < 0 ? "danger" : "success"} icon={<TrendingUp className="size-5" />} onClick={() => go("profit.dashboard", "لوحة الربحية")} />,
    );
  }
  if (canSales && sales.data) {
    const s = sales.data;
    cards.push(
      <StatCard key="sales" className="stagger" style={stagger(i++)} label="صافي المبيعات (30 يوماً)" value={fmtCompact(s.sales)} hint={`محصَّل ${fmtCompact(s.collected)} · ${s.invoices} فاتورة`} icon={<ShoppingCart className="size-5" />} onClick={() => go("sales.dashboard", "لوحة المبيعات")} />,
      <StatCard key="overdue" className="stagger" style={stagger(i++)} label="ذمم متأخرة" value={fmtCompact(s.overdue)} hint={`${s.overdueCustomers} عميل · إجمالي الذمم ${fmtCompact(s.receivables)}`} tone="danger" icon={<Scale className="size-5" />} onClick={() => go("sales.receivables", "الذمم وأعمار الديون")} />,
    );
  }
  if (canTrack && live.data) {
    const l = live.data;
    cards.push(
      <StatCard key="live" className="stagger" style={stagger(i++)} label="في الميدان الآن" value={`${l.activeReps}`} hint={`${l.inVisit} في زيارة · ${l.notStarted} لم يبدأ · ${l.visitsDone}/${l.planned} زيارة`} tone="info" icon={<MapPinned className="size-5" />} onClick={() => go("field.live", "الخريطة اللحظية")} />,
    );
  }
  if (canDecide && approvals.data) {
    cards.push(
      <StatCard key="approvals" className="stagger" style={stagger(i++)} label="بانتظار قراري" value={approvals.data.awaitingMe} hint={`${approvals.data.overdue} متأخر · ${approvals.data.pendingInScope} معلّق في نطاقي`} tone={approvals.data.awaitingMe ? "warning" : "success"} icon={<Inbox className="size-5" />} onClick={() => go("gov.approvals", "مركز الاعتمادات")} />,
    );
  }
  if (canStock && stock.data) {
    cards.push(
      <StatCard key="stock" className="stagger" style={stagger(i++)} label="طلبات مخزون معلّقة" value={stock.data.pendingRequests} hint={`في الطريق ${stock.data.inTransit} · حركات اليوم ${stock.data.movementsToday}`} tone="warning" icon={<PackageOpen className="size-5" />} onClick={() => go("inventory.requests", "طلبات المخزون")} />,
    );
  }
  if (canUsers && users.data) {
    const list = users.data.items;
    cards.push(
      <StatCard key="users" className="stagger" style={stagger(i++)} label="المستخدمون" value={users.data.totalCount} hint={`${list.filter((u) => !u.isActive).length} موقوف · ${list.filter((u) => u.isLockedOut).length} مقفل · ${list.filter((u) => u.mustChangePassword).length} بكلمة مؤقتة`} icon={<UserCog className="size-5" />} onClick={() => go("admin.users", "المستخدمون")} />,
    );
  }

  // المؤشرات العامة للصفحة الرئيسية (الرسائل، الفروع) في الشبكة نفسها، فلا يبقى صف ببطاقة وحيدة ممتدة
  cards.push(...extra);

  const attention: Attention[] = [];
  if (approvals.data?.overdue) attention.push({ key: "late", tone: "danger", icon: <AlarmClock className="size-4" />, title: `${approvals.data.overdue} طلب اعتماد تجاوز مهلته`, detail: "يُصعَّد تلقائياً للمستوى الأعلى إن لم يُحسم", open: () => go("gov.approvals", "مركز الاعتمادات") });
  else if (approvals.data?.awaitingMe) attention.push({ key: "await", tone: "warning", icon: <Inbox className="size-4" />, title: `${approvals.data.awaitingMe} طلب ينتظر قرارك`, detail: "خصومات، ائتمان، مصروفات، إغلاقات، عهد", open: () => go("gov.approvals", "مركز الاعتمادات") });
  // إنذارات الخسارة سطر واحد بحجمها وأكبرها، لا سطر لكل فاتورة: التفصيل والأسباب في شاشة الإنذارات
  if (alerts.data?.open) {
    const worst = [...alerts.data.items].sort((x, y) => x.netProfit - y.netProfit)[0];
    attention.push({
      key: "loss-alerts", tone: "danger", icon: <AlertOctagon className="size-4" />,
      title: `${alerts.data.open} إنذار خسارة مفتوح · ${fmtCompact(-Math.abs(alerts.data.openLoss))}`,
      detail: worst ? `أكبرها ${worst.invoiceNumber} (${fmtMoney(worst.netProfit)}) عند ${worst.customerName}` : "راجعها في شاشة الإنذارات",
      open: () => go("profit.alerts", "إنذارات الخسارة"),
    });
  }
  for (const w of staffing.data?.warnings ?? []) attention.push({ key: w, tone: "warning", icon: <UserRoundCog className="size-4" />, title: "توزيع الفرق", detail: w, open: () => go("org.staffing", "توزيع الفرق والمشرفين") });
  if (sales.data && sales.data.overdueCustomers > 0) attention.push({ key: "overdue", tone: "warning", icon: <Scale className="size-4" />, title: `${sales.data.overdueCustomers} عميل بذمم متأخرة (${fmtCompact(sales.data.overdue)})`, detail: "أعمار الديون وخطة التحصيل", open: () => go("sales.receivables", "الذمم وأعمار الديون") });
  if (myDay.data?.pending) attention.push({ key: "pending", tone: "info", icon: <ReceiptText className="size-4" />, title: `${myDay.data.pending} مستند معلّق بانتظار الاعتماد`, detail: "يمنع الإغلاق اليومي حتى يُحسم", open: () => go("sales.invoices", "الفواتير") });
  const openNotes = (myNotes.data ?? []).filter((n) => n.status === "Open");
  if (openNotes.length) attention.push({ key: "my-notes", tone: openNotes.some((n) => n.kind === "Warning") ? "danger" : "info", icon: <NotebookPen className="size-4" />, title: `${openNotes.length} ملاحظة أداء بانتظار اطلاعك`, detail: `من ${openNotes[0]!.authorName}: ${openNotes[0]!.body.slice(0, 80)}`, open: () => go("my.notes", "ملاحظاتي") });
  const overdueNotes = (noteSummary.data ?? []).reduce((s, n) => s + n.overdue, 0);
  if (overdueNotes) attention.push({ key: "notes-overdue", tone: "warning", icon: <NotebookPen className="size-4" />, title: `${overdueNotes} ملاحظة أداء تجاوزت موعد متابعتها`, detail: "أغلق متابعتها بنتيجتها أو جدّدها", open: () => go("team.notes", "ملاحظات الأداء") });
  if (integrity.data?.flagged) attention.push({ key: "integrity", tone: "warning", icon: <ScanSearch className="size-4" />, title: `${integrity.data.flagged} مندوب بلغ هدفه بطريقة مكلفة`, detail: `أصناف منخفضة الهامش أو خصومات مرتفعة: ${fmtCompact(integrity.data.lowMarginLoss + integrity.data.priceLoss)} من مجمل الربح`, open: () => go("profit.integrity", "كشف تحايل الأهداف") });
  if (channel.data?.pendingOrders) attention.push({ key: "dist-pending", tone: "warning", icon: <Handshake className="size-4" />, title: `${channel.data.pendingOrders} طلبية شريك بانتظار الاعتماد`, detail: "تجاوزت الائتمان المتاح للموزع/الوكيل", open: () => go("dist.orders", "طلبيات الشركاء", { status: "PendingApproval" }) });
  if (channel.data && channel.data.overdue > 0) attention.push({ key: "dist-overdue", tone: "warning", icon: <Handshake className="size-4" />, title: `ذمم شركاء متأخرة ${fmtCompact(channel.data.overdue)}`, detail: "كشوف حساب الموزعين والوكلاء وأعمار ديونهم", open: () => go("dist.dashboard", "لوحة القناة") });
  for (const low of (stock.data?.lowStock ?? []).slice(0, 2)) attention.push({ key: low.locationId + low.productName, tone: "warning", icon: <Boxes className="size-4" />, title: `رصيد منخفض: ${low.productName}`, detail: `${low.locationName} · ${fmtNumber(low.quantity, 2)}`, open: () => go("inventory.stock", "الأرصدة حسب الموقع") });

  const toneRank = { danger: 0, warning: 1, info: 2 } as const;
  attention.sort((x, y) => toneRank[x.tone] - toneRank[y.tone]);

  const shortcuts: { key: string; icon: ReactNode; label: string; screen: string; show: boolean }[] = [
    { key: "pos", icon: <ShoppingCart className="size-4" />, label: "نقطة البيع", screen: "sales.pos", show: isRep },
    { key: "trip", icon: <Footprints className="size-4" />, label: "رحلتي اليوم", screen: "field.my", show: has(Permissions.field.execute) },
    { key: "van", icon: <Truck className="size-4" />, label: "سيارتي", screen: "inventory.van", show: has(Permissions.inventory.requestCreate) },
    { key: "live", icon: <MapPinned className="size-4" />, label: "الخريطة اللحظية", screen: "field.live", show: canTrack },
    { key: "approvals", icon: <Inbox className="size-4" />, label: "مركز الاعتمادات", screen: "gov.approvals", show: canDecide },
    { key: "staffing", icon: <UserRoundCog className="size-4" />, label: "توزيع الفرق والمشرفين", screen: "org.staffing", show: canStaff },
    { key: "profit", icon: <TrendingUp className="size-4" />, label: "تحليل الربحية", screen: "profit.analysis", show: canProfit },
    { key: "centers", icon: <Trophy className="size-4" />, label: "مراكز الربحية", screen: "profit.centers", show: canProfit },
    { key: "team", icon: <Users className="size-4" />, label: "أداء الفريق", screen: "team.performance", show: canNotes },
    { key: "dist", icon: <Handshake className="size-4" />, label: "لوحة القناة", screen: "dist.dashboard", show: canDist },
    { key: "mynotes", icon: <NotebookPen className="size-4" />, label: "ملاحظاتي", screen: "my.notes", show: has(Permissions.field.execute) },
    { key: "params", icon: <Scale className="size-4" />, label: "معاملات التكلفة", screen: "profit.parameters", show: has(Permissions.profitability.costParametersManage) },
    { key: "requests", icon: <PackageOpen className="size-4" />, label: "طلبات المخزون", screen: "inventory.requests", show: canStock },
    { key: "users", icon: <Users className="size-4" />, label: "المستخدمون", screen: "admin.users", show: canUsers },
    { key: "roles", icon: <UserCog className="size-4" />, label: "الأدوار والصلاحيات", screen: "admin.roles", show: has(Permissions.identity.rolesManage) },
  ].filter((s) => s.show);

  if (cards.length === 0 && attention.length === 0 && shortcuts.length === 0) return null;

  return (
    <section className="space-y-4" aria-label="مساحة عملك">
      {cards.length > 0 && <div className="grid grid-cols-2 gap-3 xl:grid-cols-[repeat(auto-fit,minmax(13rem,1fr))]">{cards}</div>}
      {(attention.length > 0 || shortcuts.length > 0) && (
        <div className="grid grid-cols-1 gap-4 lg:grid-cols-[1.6fr_1fr]">
          <div className="rounded-xl bg-surface p-4 shadow-card ring-1 ring-line">
            <h3 className="-mx-4 -mt-4 mb-3 flex items-center gap-2 border-b border-line px-5 py-3.5 text-base font-semibold"><AlertTriangle className="size-4 text-warning" />يحتاج انتباهك</h3>
            {attention.length === 0 ? (
              <p className="py-6 text-center text-sm text-faint">لا شيء ينتظرك الآن.</p>
            ) : (
              <ul className="space-y-2">
                {attention.slice(0, 7).map((a) => (
                  <li key={a.key}>
                    <button onClick={a.open} className="group flex w-full items-start gap-3 rounded-lg p-2.5 text-start ring-1 ring-line transition hover:bg-surface-alt">
                      <span className={`mt-0.5 grid size-7 shrink-0 place-items-center rounded-lg ${a.tone === "danger" ? "bg-danger-soft text-danger" : a.tone === "warning" ? "bg-warning-soft text-warning" : "bg-info-soft text-info"}`}>{a.icon}</span>
                      <span className="min-w-0 flex-1"><b className="block text-sm">{a.title}</b><span className="line-clamp-1 text-xs text-muted" title={a.detail}>{a.detail}</span></span>
                      <ArrowLeft className="mt-1 size-4 text-faint transition group-hover:-translate-x-0.5" />
                    </button>
                  </li>
                ))}
              </ul>
            )}
          </div>
          {shortcuts.length > 0 && (
            <div className="rounded-xl bg-surface p-4 shadow-card ring-1 ring-line">
              <h3 className="-mx-4 -mt-4 mb-3 border-b border-line px-5 py-3.5 text-base font-semibold">اختصارات عملك</h3>
              <div className="grid grid-cols-2 gap-2">
                {shortcuts.map((s) => (
                  <button key={s.key} onClick={() => go(s.screen, s.label)} className="flex items-center gap-2 rounded-lg bg-surface-alt px-3 py-2.5 text-sm font-medium transition hover:bg-primary-soft hover:text-primary">
                    {s.icon}{s.label}
                  </button>
                ))}
              </div>
            </div>
          )}
        </div>
      )}
    </section>
  );
}
