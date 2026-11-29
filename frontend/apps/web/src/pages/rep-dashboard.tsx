import type { ReactNode } from "react";
import { useQuery } from "@tanstack/react-query";
import {
  ArrowLeft, Banknote, CalendarDays, CheckCircle2, CircleDot, ClipboardList, FileText, Footprints, MapPin, Navigation, NotebookPen, Package,
  PlayCircle, Receipt, Route, ShoppingCart, Store, Target, Truck, Undo2, Users, Wallet,
} from "lucide-react";
import { useAuth } from "../lib/auth";
import { fmtDate, fmtNumber, fmtTime, fmtWeekday, fmtMoney } from "../lib/format";
import { useWorkspace } from "../workspace/workspace";
import { Card, EmptyState } from "../components/ui/card";
import { PageHeader } from "../components/ui/page-header";
import { Badge } from "../components/ui/fields";
import { Skeleton, stagger } from "../components/ui/motion";
import { salesApi, type DocRef } from "../features/sales/sales-api";
import { fieldApi } from "../features/field/field-api";
import { notesApi, kindInfo } from "../features/notes/notes-api";

// ============================================================================
// لوحة تحكم المندوب: كل ما يحتاجه في يومه على شاشة واحدة بلا تمرير طويل — الإجراءات بنقرة، ومؤشرات اليوم
// مقابل أهدافها العادلة، ووتيرة الشهر، وآخر مستنداته بحالة سدادها، وخطة زياراته. كل رقم وكل سطر يفتح شاشته.
// ============================================================================

const ratio = (value: number, target: number) => (target > 0 ? Math.min(100, (value / target) * 100) : 0);

export function RepDashboard() {
  const { user } = useAuth();
  const { open } = useWorkspace();
  const go = (screen: string, title: string, params?: Record<string, string>) =>
    open({ key: params ? `${screen}:${JSON.stringify(params)}` : screen, screen, title, params });
  const sales = useQuery({ queryKey: ["home", "my-day"], queryFn: salesApi.myDay, refetchInterval: 60_000 });
  const field = useQuery({ queryKey: ["field", "my-day"], queryFn: fieldApi.myDay, refetchInterval: 60_000 });
  const notes = useQuery({ queryKey: ["notes", "mine"], queryFn: () => notesApi.mine() });
  const s = sales.data;
  const f = field.data;
  const now = new Date();
  const hour = now.getHours();
  const greeting = hour < 12 ? "صباح الخير" : "مساء الخير";

  const planned = f?.plan.length ?? 0;
  const done = f?.plan.filter((p) => p.state === "Done").length ?? 0;
  const visits = f?.visits.length ?? 0;
  const openNotes = (notes.data ?? []).filter((n) => n.status === "Open");
  // الوتيرة المتوقعة بنهاية اليوم في الشهر: ما يجب أن يكون قد تحقق لو سار بالتساوي على أيام العمل
  const monthPct = s && s.monthTarget > 0 ? (s.monthSales / s.monthTarget) * 100 : 0;
  const tripOpen = s?.hasOpenTrip ?? false;

  // الإجراءات الأربعة الأكثر تكراراً بارزة بلون معناها (بيع، تحصيل، ميدان، بضاعة)، والباقي وصول سريع مضغوط
  const main: { key: string; label: string; icon: ReactNode; onClick: () => void; style: string }[] = [
    {
      key: "sale", label: s?.visitCustomerName ? `بيع لـ ${s.visitCustomerName}` : "بيع جديد", icon: <ShoppingCart className="size-[18px]" />,
      style: "bg-primary text-primary-fg hover:bg-primary-hover",
      onClick: () => go(s?.visitCustomerId ? "sales.pos" : "field.my", s?.visitCustomerId ? "نقطة البيع" : "رحلتي اليوم"),
    },
    { key: "receipt", label: "تسجيل تحصيل", icon: <Banknote className="size-[18px]" />, style: "bg-success text-white hover:opacity-90", onClick: () => go("sales.collections", "التحصيل") },
    { key: "visit", label: tripOpen ? "زيارة جديدة" : "جولة اليوم", icon: <MapPin className="size-[18px]" />, style: "bg-surface text-warning ring-1 ring-warning/50 hover:bg-warning-soft", onClick: () => go("field.my", "رحلتي اليوم") },
    { key: "van", label: "مخزون السيارة", icon: <Truck className="size-[18px]" />, style: "bg-surface text-info ring-1 ring-info/50 hover:bg-info-soft", onClick: () => go("inventory.van", "سيارتي") },
  ];
  const quick: { key: string; label: string; icon: ReactNode; onClick: () => void }[] = [
    { key: "return", label: "مرتجع", icon: <Undo2 className="size-4" />, onClick: () => go("sales.returns", "المرتجعات") },
    { key: "plan", label: "مسار اليوم", icon: <Route className="size-4" />, onClick: () => go("planning.day", "مسار اليوم") },
    { key: "cash", label: "الصندوق والإغلاق", icon: <Wallet className="size-4" />, onClick: () => go("field.closing", "الإغلاق اليومي") },
    { key: "customers", label: "عملائي", icon: <Store className="size-4" />, onClick: () => go("crm.customers", "قائمة العملاء") },
    { key: "invoices", label: "فواتيري", icon: <FileText className="size-4" />, onClick: () => go("sales.invoices", "الفواتير") },
    { key: "products", label: "المنتجات والأسعار", icon: <Package className="size-4" />, onClick: () => go("catalog.products", "الأصناف") },
  ];

  return (
    <section className="space-y-5">
      {/* ===== الترويسة على خلفية الصفحة: من أنا واليوم وحالة رحلتي ===== */}
      <PageHeader
        title="لوحة تحكم المندوب"
        breadcrumb={["الرئيسية"]}
        subtitle={<>{greeting} {user?.fullName} — {fmtWeekday(now)} {fmtDate(now)} · {fmtTime(now)}</>}
        actions={s?.visitCustomerName ? (
          <button onClick={() => go("sales.pos", "نقطة البيع")} className="flex h-9 items-center gap-2 rounded-lg bg-success-soft px-3.5 text-sm font-semibold text-success ring-1 ring-success/30">
            <CircleDot className="size-4 animate-pulse" />في زيارة: {s.visitCustomerName}<ArrowLeft className="size-4" />
          </button>
        ) : tripOpen ? (
          <span className="flex h-9 items-center gap-2 rounded-lg bg-info-soft px-3.5 text-sm font-semibold text-info ring-1 ring-info/30"><Navigation className="size-4" />رحلتك مفتوحة · {done} من {planned} زيارة</span>
        ) : (
          <button onClick={() => go("field.my", "رحلتي اليوم")} className="flex h-9 items-center gap-2 rounded-lg bg-primary px-3.5 text-sm font-semibold text-primary-fg hover:bg-primary-hover">
            <PlayCircle className="size-4" />ابدأ رحلتك اليوم
          </button>
        )}
      />

      {/* ===== الإجراءات: أربعة رئيسية في صف واحد، ثم وصول سريع ===== */}
      <div className="space-y-2.5">
        <div className="grid grid-cols-2 gap-2.5 lg:grid-cols-4">
          {main.map((a) => (
            <button key={a.key} onClick={a.onClick} className={`flex h-11 min-w-0 items-center justify-center gap-2 rounded-lg px-3 text-sm font-semibold shadow-card transition ${a.style}`}>
              {a.icon}<span className="truncate">{a.label}</span>
            </button>
          ))}
        </div>
        <div className="flex flex-wrap items-center gap-2">
          <span className="text-xs font-semibold text-faint">وصول سريع:</span>
          {quick.map((a) => (
            <button key={a.key} onClick={a.onClick} className="inline-flex h-[30px] items-center gap-1.5 rounded-md bg-surface px-2.5 text-[13px] text-muted ring-1 ring-line transition hover:text-primary hover:ring-primary/40">
              {a.icon}{a.label}
            </button>
          ))}
        </div>
      </div>

      {/* ===== مؤشرات اليوم مقابل أهدافها ===== */}
      <div className="grid grid-cols-2 gap-3 lg:grid-cols-5">
        {sales.isPending ? [0, 1, 2, 3, 4].map((k) => <Skeleton key={k} className="h-[118px] !rounded-xl" />) : (
          <>
            <Kpi index={2} label="مبيعات اليوم" value={fmtMoney(s?.netSales)} unit="ر.ي" icon={<ShoppingCart className="size-4" />}
              progress={ratio(s?.netSales ?? 0, s?.dailyTarget ?? 0)} tone="primary"
              hint={s?.dailyTarget ? `هدف اليوم ${fmtMoney(s.dailyTarget)} · ${s.invoices} فاتورة`
                : s?.monthTarget ? `${s.invoices} فاتورة · بلغت هدف الشهر` : `${s?.invoices ?? 0} فاتورة · لا هدف لهذا الشهر`}
              onClick={() => go("sales.invoices", "الفواتير")} />
            <Kpi index={3} label="تحصيل اليوم" value={fmtMoney(s?.collected)} unit="ر.ي" icon={<Banknote className="size-4" />}
              progress={ratio(s?.collected ?? 0, s?.dueToCollect ?? 0)} tone="success"
              hint={s?.dueToCollect ? `المستحق حتى اليوم ${fmtMoney(s.dueToCollect)}` : "لا مستحقات حالّة"}
              onClick={() => go("sales.collections", "التحصيل")} />
            <Kpi index={4} label="الزيارات" value={`${done} / ${planned}`} icon={<Footprints className="size-4" />}
              progress={ratio(done, planned)} tone="info"
              hint={`نسبة التنفيذ ${fmtNumber(ratio(done, planned), 0)}%${visits > done ? ` · ${visits - done} خارج الخطة` : ""}`}
              onClick={() => go("field.my", "رحلتي اليوم")} />
            <Kpi index={5} label="صندوق التحصيل" value={fmtMoney(s?.cashInHand)} unit="ر.ي" icon={<Wallet className="size-4" />} tone="warning"
              hint={`منه مبيعات نقدية ${fmtMoney(s?.cashSales)} · يُسلَّم في الإغلاق`}
              onClick={() => go("field.closing", "الإغلاق اليومي")} />
            <Kpi index={6} label="العملاء" value={fmtMoney(s?.customers)} icon={<Users className="size-4" />} tone={s?.overdueCustomers ? "danger" : "primary"}
              hint={`نشط (60 يوماً) · متأخر: ${s?.overdueCustomers ?? 0}`}
              onClick={() => go("crm.customers", "قائمة العملاء")} />
          </>
        )}
      </div>

      {/* ===== وتيرة الشهر ===== */}
      {s && s.monthTarget > 0 && (
        <Card className="stagger" style={stagger(7)}>
          <div className="flex flex-wrap items-center justify-between gap-3">
            <h3 className="flex items-center gap-2 font-bold"><Target className="size-4 text-primary" />هدف الشهر</h3>
            <span className="text-sm text-muted">
              <b className="tabular-nums text-fg">{fmtMoney(s.monthSales)}</b> من {fmtMoney(s.monthTarget)} ر.ي (قبل الضريبة) · تبقى {s.workDaysLeft} يوم عمل
            </span>
          </div>
          <div className="mt-3 h-3 overflow-hidden rounded-full bg-surface-alt">
            <div className={`h-full rounded-full ${monthPct >= 100 ? "bg-success" : "bg-primary"}`} style={{ width: `${Math.min(monthPct, 100)}%` }} />
          </div>
          <p className="mt-2 text-xs text-muted">
            أنجزت <b className="tabular-nums text-fg">{fmtNumber(monthPct, 1)}%</b> من هدفك.
            {monthPct < 100 && s.dailyTarget > 0 && <> لتبلغه تحتاج <b className="tabular-nums text-fg">{fmtMoney(s.dailyTarget)}</b> ر.ي يومياً في ما تبقى.</>}
            {monthPct >= 100 && " بلغت هدف الشهر — حافظ على مزيج الأصناف."}
          </p>
        </Card>
      )}

      {openNotes.length > 0 && (
        <button onClick={() => go("my.notes", "ملاحظاتي")} className="lift flex w-full items-center gap-3 rounded-xl bg-info-soft p-4 text-start text-sm text-info">
          <NotebookPen className="size-5 shrink-0" />
          <span className="min-w-0 flex-1">
            <b>{openNotes.length} ملاحظة أداء بانتظار اطلاعك</b>
            <span className="block truncate text-xs opacity-90">{openNotes[0]!.authorName}: {openNotes[0]!.body}</span>
          </span>
          <Badge tone={kindInfo[openNotes[0]!.kind].tone}>{kindInfo[openNotes[0]!.kind].label}</Badge>
          <ArrowLeft className="size-4" />
        </button>
      )}

      {/* ===== آخر المستندات + خطة اليوم ===== */}
      <div className="grid grid-cols-1 gap-4 xl:grid-cols-[1.4fr_1fr]">
        <Card padded={false} className="stagger" style={stagger(8)}>
          <div className="flex items-center justify-between border-b border-line px-5 py-3.5">
            <div>
              <h3 className="text-base font-semibold">آخر الفواتير والتحصيلات</h3>
              <p className="text-xs text-muted">{s ? `${s.invoices} فاتورة اليوم${s.pending ? ` · ${s.pending} بانتظار الاعتماد` : ""}` : "…"}</p>
            </div>
            <button onClick={() => go("sales.invoices", "الفواتير")} className="flex items-center gap-1 text-xs font-semibold text-primary hover:underline">الكل<ArrowLeft className="size-3.5" /></button>
          </div>
          {sales.isPending ? <div className="space-y-2 p-4">{[0, 1, 2].map((k) => <Skeleton key={k} className="h-12" />)}</div>
            : (s?.recent ?? []).length === 0 ? <EmptyState icon={<ClipboardList className="size-6" />} title="لا مستندات اليوم" description="ابدأ رحلتك وزر أول عميل في خطتك." />
            : (
              <ul className="divide-y divide-line">
                {s!.recent.map((d) => <DocRow key={d.kind + d.id} doc={d} onOpen={() => go(d.kind === "Invoice" ? "sales.invoice" : "sales.receipt", d.number ?? d.customerName, { id: d.id })} />)}
              </ul>
            )}
        </Card>

        <Card padded={false} className="stagger" style={stagger(9)}>
          <div className="flex items-center justify-between border-b border-line px-5 py-3.5">
            <div>
              <h3 className="text-base font-semibold">خطة اليوم</h3>
              <p className="text-xs text-muted">{planned ? `${planned} زيارة مخططة · ${done} منجزة` : "لا خطة منشورة لليوم"}</p>
            </div>
            <button onClick={() => go("planning.day", "مسار اليوم")} className="flex items-center gap-1 text-xs font-semibold text-primary hover:underline"><CalendarDays className="size-3.5" />المسار</button>
          </div>
          {field.isPending ? <div className="space-y-2 p-4">{[0, 1, 2].map((k) => <Skeleton key={k} className="h-12" />)}</div>
            : planned === 0 ? <EmptyState icon={<Route className="size-6" />} title="لا زيارات مخططة اليوم" description="يمكنك تسجيل زيارة خارج الخطة من «رحلتي اليوم»." />
            : (
              <ol className="max-h-96 divide-y divide-line overflow-y-auto">
                {f!.plan.map((p) => (
                  <li key={p.customerId + p.sequence}>
                    <button onClick={() => go("field.my", "رحلتي اليوم")} className="flex w-full items-center gap-3 px-4 py-3 text-start hover:bg-surface-alt/60">
                      <span className={`grid size-8 shrink-0 place-items-center rounded-full text-xs font-bold ${p.state === "Done" ? "bg-success-soft text-success" : p.state === "InProgress" ? "bg-info-soft text-info" : "bg-surface-alt text-muted"}`}>
                        {p.state === "Done" ? <CheckCircle2 className="size-4" /> : p.sequence}
                      </span>
                      <span className="min-w-0 flex-1">
                        <b className="block truncate text-sm">{p.customerName}</b>
                        <span className="text-[11px] text-muted">{p.plannedTime ? `الموعد ${p.plannedTime.slice(0, 5)}` : "بلا موعد"}</span>
                      </span>
                      <Badge tone={p.state === "Done" ? "green" : p.state === "InProgress" ? "blue" : "slate"}>{p.state === "Done" ? "تمت" : p.state === "InProgress" ? "جارية" : "قادمة"}</Badge>
                    </button>
                  </li>
                ))}
              </ol>
            )}
        </Card>
      </div>
    </section>
  );
}

function Kpi({ index, label, value, unit, icon, hint, progress, tone, onClick }: {
  index: number; label: string; value: string; unit?: string; icon: ReactNode; hint: string; progress?: number;
  tone: "primary" | "success" | "info" | "warning" | "danger"; onClick: () => void;
}) {
  const colors = {
    primary: { text: "text-primary", bar: "bg-primary" },
    success: { text: "text-success", bar: "bg-success" },
    info: { text: "text-info", bar: "bg-info" },
    warning: { text: "text-warning", bar: "bg-warning" },
    danger: { text: "text-danger", bar: "bg-danger" },
  }[tone];
  return (
    <button onClick={onClick} className="lift stagger flex min-w-0 flex-col gap-1 rounded-xl bg-surface px-3.5 py-3 text-start sm:gap-1.5 sm:px-5 sm:py-4 shadow-card ring-1 ring-line hover:ring-line-strong" style={stagger(index)}>
      <span className="flex items-center gap-2 text-xs font-semibold text-muted">
        <span className={colors.text}>{icon}</span>{label}
      </span>
      <span className={`text-[1.375rem] font-bold leading-tight tabular-nums ${colors.text}`}>{value}{unit && <span className="ms-1 text-xs font-semibold text-muted">{unit}</span>}</span>
      {progress !== undefined && (
        <span className="block h-1.5 overflow-hidden rounded-full bg-surface-alt"><span className={`block h-full rounded-full ${colors.bar} transition-[width] duration-500`} style={{ width: `${progress}%` }} /></span>
      )}
      <span className="truncate text-xs text-faint">{hint}</span>
    </button>
  );
}

function DocRow({ doc, onOpen }: { doc: DocRef; onOpen: () => void }) {
  const isInvoice = doc.kind === "Invoice";
  const pending = doc.status === "PendingApproval";
  const settlement = !isInvoice ? null
    : pending ? { label: "بانتظار الاعتماد", tone: "amber" as const }
    : doc.balance <= 0 ? { label: "مسددة", tone: "green" as const }
    : doc.balance < doc.amount ? { label: "مسددة جزئياً", tone: "blue" as const }
    : { label: "غير مسددة", tone: "red" as const };
  return (
    <li>
      <button onClick={onOpen} className="flex w-full items-center gap-3 px-4 py-3 text-start hover:bg-surface-alt/60">
        <span className={`grid size-9 shrink-0 place-items-center rounded-lg ${isInvoice ? "bg-primary-soft text-primary" : "bg-success-soft text-success"}`}>
          {isInvoice ? <FileText className="size-4" /> : <Receipt className="size-4" />}
        </span>
        <span className="min-w-0 flex-1">
          <b className="block font-mono text-xs">{doc.number ?? "— بلا رقم بعد"}</b>
          <span className="block truncate text-xs text-muted">{doc.customerName} · {fmtTime(doc.atUtc)}{isInvoice && doc.paymentType && ` · ${doc.paymentType === "Cash" ? "نقدي" : "آجل"}`}</span>
        </span>
        <b className="shrink-0 tabular-nums">{fmtMoney(doc.amount)} <span className="text-[11px] font-normal text-muted">ر.ي</span></b>
        {settlement ? <Badge tone={settlement.tone} dot>{settlement.label}</Badge> : <Badge tone="green" dot>سند قبض</Badge>}
      </button>
    </li>
  );
}
