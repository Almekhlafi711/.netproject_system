import { useEffect, useMemo, useState } from "react";
import { useAction } from "../../lib/use-action";
import { useQuery } from "@tanstack/react-query";
import {
  AlertTriangle, Banknote, Briefcase, Camera, Check, CheckCircle2, ClipboardList, FileCheck2, Hourglass, Minus, Navigation, Paperclip, Plus, ReceiptText,
  RotateCcw, Scale, ShieldCheck, Upload, Wallet,
} from "lucide-react";
import { can, errorMessage, Permissions } from "@smartrep/shared";
import { useAuth } from "../../lib/auth";
import { fmtDate, fmtDateTime, fmtMoney, fmtNumber, toIso } from "../../lib/format";
import { SummaryList } from "../../components/ui/detail";
import { FormModal } from "../../components/ui/form-modal";
import { Button } from "../../components/ui/button";
import { Card, EmptyState, StatCard } from "../../components/ui/card";
import { DonutChart } from "../../components/ui/charts";
import { DataTable, type Column } from "../../components/ui/data-table";
import { Badge, Field, SelectInput, StatusBadge, TextArea, TextInput } from "../../components/ui/fields";
import { Segmented } from "../../components/ui/segmented";
import { PageHeader } from "../../components/ui/page-header";
import { CountUp, Skeleton, stagger } from "../../components/ui/motion";
import { toast } from "../../components/ui/toast";
import { useWorkspace } from "../../workspace/workspace";
import {
  categoryInfo, closingStatusInfo, custodyStatusInfo, expenseStatusInfo, financeApi, type ClosingView, type CustodyKind, type CustodyStatus, type CustodyView,
  type ExpenseCategory, type ExpenseRow,
} from "./finance-api";
import { fieldApi } from "./field-api";

const money = fmtMoney;

// ============================================================================
// المصروفات: المندوب يسجل مصروفاته، والمشرف/الإدارة يرون مصروفات نطاقهم بتوزيعها
// ============================================================================

export function ExpensesScreen() {
  const { user } = useAuth();
  const isRep = can(user, Permissions.field.expensesCreate);
  const [adding, setAdding] = useState(false);
  const [range, setRange] = useState({ from: toIso(new Date(Date.now() - 29 * 864e5)), to: toIso(new Date()) });
  const [status, setStatus] = useState("");
  const [page, setPage] = useState(1);
  const list = useQuery({ queryKey: ["field", "expenses", range, status], queryFn: () => financeApi.expenses({ ...range, status }) });
  const d = list.data;

  const columns: Column<ExpenseRow>[] = [
    { key: "date", header: "التاريخ", value: (e) => e.spentAtUtc, render: (e) => <span className="text-sm text-muted">{fmtDateTime(e.spentAtUtc)}</span> },
    { key: "rep", header: "المندوب", value: (e) => e.repName, hidden: isRep, render: (e) => <span className="text-sm font-semibold">{e.repName}</span> },
    {
      key: "item", header: "البند", value: (e) => `${categoryInfo[e.category].label} ${e.description}`,
      render: (e) => (
        <span className="block min-w-0">
          <span className="inline-flex items-center gap-1.5 font-semibold"><span aria-hidden>{categoryInfo[e.category].emoji}</span>{categoryInfo[e.category].label}</span>
          <span className="block text-xs text-muted">
            {e.description}
            {e.hasAttachment && (
              <button type="button" onClick={() => void financeApi.openAttachment("Expense", e.id).catch((err) => toast.error("تعذر الفتح", errorMessage(err)))}
                className="ms-1.5 inline-flex items-center gap-0.5 font-semibold text-primary hover:underline"><Paperclip className="size-3" />المستند</button>
            )}
          </span>
        </span>
      ),
    },
    { key: "status", header: "الحالة", value: (e) => e.status, render: (e) => <StatusBadge map={expenseStatusInfo} value={e.status} /> },
    { key: "amount", header: "المبلغ", value: (e) => e.amount, render: (e) => <b className="tabular-nums">{money(e.amount)}</b> },
  ];

  return (
    <section className="space-y-5">
      <PageHeader title={isRep ? "مصروفاتي" : "المصروفات الميدانية"} breadcrumb={["التتبع الميداني", "المصروفات"]} icon={<ReceiptText className="size-5" />}
        subtitle={`كل مصروف بمستند داخل رحلة مفتوحة (FR-14). حتى ${money(d?.autoApproveMax)} ر.ي يُقبل تلقائياً، وما فوقه يحتاج اعتماداً ومرفقاً`}
        actions={isRep && <Button variant="primary" icon={<Plus className="size-4" />} onClick={() => setAdding(true)}>مصروف جديد</Button>} />

      <div className="grid grid-cols-1 gap-4 lg:grid-cols-[minmax(0,1fr)_340px]">
        <div className="space-y-4">
          <div className="grid grid-cols-2 gap-3 lg:grid-cols-3">
            <StatCard label="معتمد" value={money(d?.approved)} hint="ر.ي · يُخصم من النقدية المتوقعة" icon={<CheckCircle2 className="size-5" />} tone="success" />
            <StatCard label="بانتظار الاعتماد" value={money(d?.pending)} hint="ر.ي" icon={<Hourglass className="size-5" />} tone="warning" onClick={() => setStatus("PendingApproval")} />
            <StatCard label="عدد المصروفات" value={String(d?.items.length ?? "…")} icon={<ReceiptText className="size-5" />} />
          </div>
          <DataTable columns={columns} rows={(d?.items ?? []).slice((page - 1) * 20, page * 20)} rowKey={(e) => e.id} total={d?.items.length} page={page} pageSize={20}
            onPageChange={setPage} isLoading={list.isPending} error={list.error ? errorMessage(list.error) : null} emptyText="لا مصروفات في الفترة." exportName="expenses"
            filters={<>
              <div className="flex items-center gap-2">
                <TextInput type="date" value={range.from} max={range.to} onChange={(e) => { if (e.target.value) { setRange((r) => ({ ...r, from: e.target.value })); setPage(1); } }} aria-label="من" className="w-40" />
                <span className="text-faint">←</span>
                <TextInput type="date" value={range.to} min={range.from} onChange={(e) => { if (e.target.value) { setRange((r) => ({ ...r, to: e.target.value })); setPage(1); } }} aria-label="إلى" className="w-40" />
              </div>
              <div className="w-44"><SelectInput value={status} onChange={(e) => { setStatus(e.target.value); setPage(1); }} placeholder="كل الحالات" aria-label="الحالة"
                options={Object.entries(expenseStatusInfo).map(([k, v]) => ({ value: k, label: v.label }))} /></div>
            </>} />
        </div>
        <Card>
          <h3 className="mb-4 font-bold">التوزيع حسب الفئة</h3>
          {d && d.byCategory.length > 0
            ? <DonutChart data={d.byCategory.map((c) => ({ label: categoryInfo[c.category].label, value: c.amount }))} colors={d.byCategory.map((c) => categoryInfo[c.category].color)} centerLabel="ر.ي" format={money} />
            : <p className="py-8 text-center text-sm text-faint">لا بيانات</p>}
        </Card>
      </div>
      <ExpenseModal open={adding} limit={d?.autoApproveMax ?? 10_000} onClose={() => setAdding(false)} />
    </section>
  );
}

/** تسجيل مصروف: فئة بنقرة، مبلغ، بيان، وصورة المستند (بالكاميرا مباشرة على الهاتف). */
export function ExpenseModal({ open, limit, onClose }: { open: boolean; limit: number; onClose: () => void }) {
  const [category, setCategory] = useState<ExpenseCategory>("Fuel");
  const [amount, setAmount] = useState(0);
  const [description, setDescription] = useState("");
  const [file, setFile] = useState<File | null>(null);
  useEffect(() => { if (open) { setCategory("Fuel"); setAmount(0); setDescription(""); setFile(null); } }, [open]);
  const needsApproval = amount > limit;

  const save = useAction({
    run: () => financeApi.recordExpense(category, amount, description, file),
    failure: "تعذر تسجيل المصروف",
    invalidate: [["field"]],
    onSuccess: (r) => {
      if (r.status === "Approved") toast.success("سُجل المصروف واعتُمد تلقائياً");
      else toast.info("سُجل المصروف وأُرسل للاعتماد", "يصلك إشعار بالقرار.");
      onClose();
    },
  });

  return (
    <FormModal open={open} onClose={onClose} size="lg" title="مصروف رحلة"
      submitLabel={<>{needsApproval ? "إرسال للاعتماد" : "تسجيل"}</>} submitIcon={<Check className="size-4" />} submitting={save.isPending} canSubmit={!(!amount || !description.trim() || (needsApproval && !file))} onSubmit={() => save.mutate()} submitOnEnter={false}>
      <div className="space-y-4">
        <div className="grid grid-cols-4 gap-2 sm:grid-cols-7">
          {(Object.keys(categoryInfo) as ExpenseCategory[]).map((c) => (
            <button key={c} onClick={() => setCategory(c)}
              className={`flex flex-col items-center gap-1 rounded-xl p-2.5 text-xs font-medium ring-1 transition ${category === c ? "bg-primary-soft text-primary ring-primary" : "ring-line hover:bg-surface-alt"}`}>
              <span className="text-xl">{categoryInfo[c].emoji}</span>{categoryInfo[c].label}
            </button>
          ))}
        </div>
        <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
          <Field label="المبلغ (ريال)" required><TextInput type="number" min={0} value={amount || ""} onChange={(e) => setAmount(Number(e.target.value) || 0)} className="!text-lg !font-bold" /></Field>
          <Field label="البيان" required><TextInput value={description} onChange={(e) => setDescription(e.target.value)} placeholder="مثل: تعبئة وقود محطة حدة" /></Field>
        </div>
        <label className={`flex cursor-pointer items-center gap-3 rounded-xl border-2 border-dashed p-4 transition ${file ? "border-success bg-success-soft/40" : needsApproval ? "border-warning bg-warning-soft/40" : "border-line hover:bg-surface-alt"}`}>
          <span className="grid size-11 place-items-center rounded-xl bg-surface shadow-sm">{file ? <FileCheck2 className="size-5 text-success" /> : <Camera className="size-5 text-muted" />}</span>
          <span className="min-w-0 flex-1 text-sm">
            <b className="block">{file ? file.name : "صورة الإيصال أو الفاتورة"}</b>
            <span className="text-xs text-muted">{file ? `${fmtNumber(file.size / 1024, 0)} KB · اضغط للتغيير` : needsApproval ? `مطلوبة: المبلغ فوق ${money(limit)} ر.ي` : "اختيارية لهذا المبلغ — التقط صورة أو اختر ملفاً"}</span>
          </span>
          <input type="file" accept="image/*,application/pdf" capture="environment" className="sr-only" onChange={(e) => setFile(e.target.files?.[0] ?? null)} />
        </label>
        {needsApproval && <p className="flex items-center gap-2 rounded-lg bg-warning-soft px-3 py-2 text-xs text-warning"><ShieldCheck className="size-4" />فوق حد القبول التلقائي ({money(limit)} ر.ي): يدخل دورة الاعتماد، ولا يُقفل يومك حتى يُحسم.</p>}
      </div>
    </FormModal>
  );
}

// ============================================================================
// الإغلاق اليومي (للمندوب): الملخص ← العوائق ← عدّ النقد بالفئات ← المطابقة ← التقديم
// ============================================================================

export function ClosingScreen() {
  const { open } = useWorkspace();
  const preview = useQuery({ queryKey: ["field", "closing"], queryFn: financeApi.closingPreview, refetchInterval: 15_000 });
  const [counts, setCounts] = useState<Record<string, number>>({});
  const [manual, setManual] = useState<number | null>(null);
  const [notes, setNotes] = useState("");
  const p = preview.data;
  const counted = Object.entries(counts).reduce((s, [d, n]) => s + Number(d) * n, 0);
  const actual = manual ?? counted;
  const variance = p ? actual - p.expectedCash : 0;
  const within = p ? Math.abs(variance) <= p.tolerance : true;

  const submit = useAction({
    run: () => financeApi.submitClosing({ actualCash: actual, denominations: manual === null ? counts : undefined, notes: notes || null }),
    failure: "تعذر الإغلاق",
    invalidate: [["field"], ["sales"]],
    onSuccess: (r) => {
      if (r.status === "Closed") toast.success("أُقفل يومك ✓", "تطابقت النقدية وأُقفلت الرحلة.");
      else toast.info("أُرسل الإغلاق للمشرف", `فرق ${money(Math.abs(r.variance))} ر.ي فوق التسامح — الرحلة متوقفة حتى القرار.`);
    },
  });

  if (preview.isPending) return <div className="space-y-4"><Skeleton className="h-40 !rounded-2xl" /><Skeleton className="h-80 !rounded-xl" /></div>;
  if (!p) return null;
  const latest = p.latest;

  // لا رحلة مفتوحة: إما مُقفل (اعرض آخر إغلاق) أو لم تبدأ بعد
  if (!p.hasTrip) {
    return (
      <section className="space-y-5">
        <PageHeader title="الإغلاق اليومي" breadcrumb={["التتبع الميداني", "الإغلاق اليومي"]} icon={<Wallet className="size-5" />} />
        {latest ? <ClosingCard closing={latest} /> : (
          <Card><EmptyState icon={<Navigation className="size-6" />} title="لا رحلة مفتوحة" description="ابدأ رحلتك من «رحلتي اليوم»؛ الإغلاق يتم في نهاية يوم العمل." /></Card>
        )}
      </section>
    );
  }

  const pendingApproval = p.tripStatus === "ClosingPending";
  const blockers = [
    p.hasOpenVisit && { text: "لديك زيارة مفتوحة — سجّل الانصراف أولاً", action: () => open({ key: "field.my", screen: "field.my", title: "رحلتي اليوم" }) },
    p.pendingOperations > 0 && { text: `${p.pendingOperations} عملية بانتظار الاعتماد (فاتورة، مرتجع، أو مصروف)`, action: undefined },
  ].filter(Boolean) as { text: string; action?: () => void }[];

  return (
    <section className="space-y-5">
      <PageHeader title="الإغلاق اليومي والمطابقة" breadcrumb={["التتبع الميداني", "الإغلاق اليومي"]} icon={<Wallet className="size-5" />}
        subtitle={`يوم ${p.date ? fmtDate(p.date, { weekday: "long", day: "numeric", month: "long" }) : ""} — النظام يحتسب المتوقع، وأنت تعدّ الفعلي، والفرق يُوثَّق (UC-19)`} />

      {/* ملخص اليوم */}
      <div className="hero-panel animate-in grid grid-cols-1 gap-3 rounded-2xl p-5 text-white shadow-card sm:grid-cols-4" style={{ background: "linear-gradient(135deg, var(--sr-header), var(--sr-header-2))" }}>
        <DayStat label="الزيارات (المنفذة / المخططة)" value={`${p.visits} / ${p.plannedStops || p.visits}`} sub={`${fmtNumber(p.distanceKm, 1)} كم من نقاط التتبع`} />
        <DayStat label="المبيعات" value={money(p.salesTotal)} sub={`${p.invoices} فاتورة · نقدي ${money(p.cashSales)}`} />
        <DayStat label="المحصَّل نقداً" value={money(p.cashCollected)} sub={p.otherCollected ? `+ ${money(p.otherCollected)} شيكات وحوالات` : "مع السداد الفوري للنقدي"} />
        <DayStat label="المصروفات المعتمدة" value={money(p.expensesTotal)} sub={p.reimbursement > 0 ? `مستحق لك ${money(p.reimbursement)}` : "تُخصم من النقد المتوقع"} />
      </div>

      {pendingApproval ? (
        <Card className="text-center">
          <span className="mx-auto grid size-16 place-items-center rounded-full bg-warning-soft text-warning"><Hourglass className="size-8 animate-pulse" /></span>
          <h3 className="mt-3 text-lg font-bold">إغلاقك بانتظار المشرف</h3>
          <p className="mt-1 text-sm text-muted">الفرق تجاوز التسامح، فالرحلة متوقفة حتى القرار. يصلك إشعار فور حسمه.</p>
          {latest && <div className="mx-auto mt-4 max-w-md"><ClosingCard closing={latest} compact /></div>}
        </Card>
      ) : (
        <div className="grid grid-cols-1 items-start gap-4 lg:grid-cols-[minmax(0,1fr)_380px]">
          <Card className="space-y-4">
            {latest?.status === "Returned" && (
              <div className="flex gap-2 rounded-lg bg-info-soft px-3 py-2 text-sm text-info"><RotateCcw className="mt-0.5 size-4 shrink-0" />
                <div><b>أعاده المشرف للتصحيح:</b> «{latest.decisionNote}» — {latest.decidedByName}. أعد العد وقدّم من جديد.</div>
              </div>
            )}
            <div className="flex items-center justify-between">
              <h3 className="font-bold">عدّ النقد بالفئات</h3>
              <button onClick={() => setManual(manual === null ? actual : null)} className="text-xs font-semibold text-primary hover:underline">{manual === null ? "إدخال الإجمالي مباشرة" : "العدّ بالفئات"}</button>
            </div>
            {manual === null ? (
              <div className="grid grid-cols-1 gap-2 sm:grid-cols-2">
                {p.denominations.map((d) => {
                  const n = counts[d] ?? 0;
                  return (
                    <div key={d} className="flex items-center gap-3 rounded-xl p-2.5 ring-1 ring-line">
                      <span className="grid h-11 w-16 place-items-center rounded-lg bg-gradient-to-br from-emerald-600 to-emerald-800 font-mono text-sm font-bold text-white shadow-inner">{d}</span>
                      <div className="inline-flex items-center rounded-lg ring-1 ring-line">
                        <button onClick={() => setCounts((c) => ({ ...c, [d]: Math.max(0, n - 1) }))} className="grid size-8 place-items-center text-muted hover:text-fg" aria-label="إنقاص"><Minus className="size-3.5" /></button>
                        <TextInput type="number" min={0} value={n} onChange={(e) => setCounts((c) => ({ ...c, [d]: Math.max(0, Math.floor(Number(e.target.value) || 0)) }))}
                          className="!h-8 !w-16 !rounded-none !border-0 !border-x !border-line !px-1 text-center" aria-label={`عدد ورقة ${d}`} />
                        <button onClick={() => setCounts((c) => ({ ...c, [d]: n + 1 }))} className="grid size-8 place-items-center text-muted hover:text-fg" aria-label="زيادة"><Plus className="size-3.5" /></button>
                      </div>
                      <span className="ms-auto font-bold tabular-nums">{money(d * n)}</span>
                    </div>
                  );
                })}
              </div>
            ) : (
              <Field label="النقد الفعلي (ريال)"><TextInput type="number" min={0} value={manual} onChange={(e) => setManual(Math.max(0, Number(e.target.value) || 0))} className="!text-lg !font-bold" /></Field>
            )}
            <Field label="ملاحظة (اختيارية)"><TextArea value={notes} onChange={(e) => setNotes(e.target.value)} placeholder="سبب أي فرق: عملة تالفة، خطأ في الباقي…" /></Field>
          </Card>

          <Card className="space-y-4 lg:sticky lg:top-2">
            <h3 className="font-bold">المطابقة</h3>
            <SummaryList rows={[
              { label: "المحصَّل نقداً", value: money(p.cashCollected) },
              { label: "ناقص المصروفات المعتمدة", value: `\u200E− ${money(Math.min(p.expensesTotal, p.cashCollected))}` },
              { label: "المتوقع في يدك", value: money(p.expectedCash), total: true },
              { label: <b className="text-fg">الفعلي المعدود</b>, value: <span className="text-2xl font-black"><CountUp value={Math.round(actual)} /></span> },
            ]} />
            <div className={`rounded-xl p-3 text-center ${within ? "bg-success-soft text-success" : "bg-danger-soft text-danger"}`}>
              <p className="text-xs font-semibold">{variance === 0 ? "مطابق تماماً" : variance < 0 ? "عجز" : "زيادة"}</p>
              <p className="text-2xl font-black tabular-nums">{variance === 0 ? "✓" : `\u200E${variance > 0 ? "+" : "−"}${money(Math.abs(variance))}`}</p>
              <p className="text-[11px] opacity-80">التسامح ± {money(p.tolerance)} ر.ي — {within ? "يُقفل اليوم فوراً" : "سيُرفع للمشرف"}</p>
            </div>
            {blockers.length > 0 && (
              <ul className="space-y-1.5">
                {blockers.map((b) => (
                  <li key={b.text} className="flex items-start gap-2 rounded-lg bg-warning-soft px-3 py-2 text-xs text-warning">
                    <AlertTriangle className="mt-0.5 size-3.5 shrink-0" />
                    <span className="flex-1">{b.text}</span>
                    {b.action && <button onClick={b.action} className="font-bold underline">فتح</button>}
                  </li>
                ))}
              </ul>
            )}
            <Button variant="primary" className="h-12 w-full text-base" disabled={blockers.length > 0} loading={submit.isPending}
              icon={within ? <CheckCircle2 className="size-5" /> : <Scale className="size-5" />} onClick={() => submit.mutate()}>
              {within ? "إقفال اليوم" : "تقديم الإغلاق للمشرف"}
            </Button>
          </Card>
        </div>
      )}
    </section>
  );
}

function DayStat({ label, value, sub }: { label: string; value: string; sub: string }) {
  return <div><p className="text-xs text-white/60">{label}</p><p dir="ltr" className="text-end text-xl font-bold tabular-nums">{value}</p><p className="text-[11px] text-white/50">{sub}</p></div>;
}

function ClosingCard({ closing: c, compact }: { closing: ClosingView; compact?: boolean }) {
  const short = c.cashVariance < 0;
  return (
    <div className={`rounded-xl ring-1 ring-line ${compact ? "p-3 text-start" : "bg-surface p-5 shadow-card"}`}>
      <div className="flex items-center justify-between">
        <p className="font-bold">إغلاق {fmtDate(c.date)}</p>
        <Badge tone={closingStatusInfo[c.status].tone} dot>{closingStatusInfo[c.status].label}</Badge>
      </div>
      <dl className="mt-3 grid grid-cols-3 gap-2 text-center text-sm">
        <div className="rounded-lg bg-surface-alt p-2"><dt className="text-[11px] text-muted">المتوقع</dt><dd className="font-bold tabular-nums">{money(c.expectedCash)}</dd></div>
        <div className="rounded-lg bg-surface-alt p-2"><dt className="text-[11px] text-muted">الفعلي</dt><dd className="font-bold tabular-nums">{money(c.actualCash)}</dd></div>
        <div className={`rounded-lg p-2 ${c.cashVariance === 0 ? "bg-success-soft text-success" : short ? "bg-danger-soft text-danger" : "bg-info-soft text-info"}`}>
          <dt className="text-[11px]">{c.cashVariance === 0 ? "مطابق" : short ? "عجز" : "زيادة"}</dt><dd className="font-bold tabular-nums">{money(Math.abs(c.cashVariance))}</dd>
        </div>
      </dl>
      {c.decisionNote && <p className="mt-2 text-xs text-muted">{c.decidedByName}: «{c.decisionNote}»</p>}
    </div>
  );
}

// ============================================================================
// الإغلاقات اليومية (للمشرف والإدارة)
// ============================================================================

export function ClosingsScreen() {
  const { open } = useWorkspace();
  const [status, setStatus] = useState("");
  const [page, setPage] = useState(1);
  const list = useQuery({ queryKey: ["field", "closings", status], queryFn: () => financeApi.closings({ status }), refetchInterval: 30_000 });
  const rows = useMemo(() => list.data ?? [], [list.data]);
  const totals = useMemo(() => ({
    expected: rows.reduce((s, r) => s + r.expectedCash, 0),
    shortage: rows.filter((r) => r.cashVariance < 0).reduce((s, r) => s + -r.cashVariance, 0),
    pending: rows.filter((r) => r.status === "PendingApproval").length,
  }), [rows]);

  const columns: Column<ClosingView>[] = [
    { key: "date", header: "اليوم", value: (c) => c.date, render: (c) => <span className="whitespace-nowrap text-sm">{fmtDate(c.date)}</span> },
    { key: "rep", header: "المندوب", value: (c) => c.repName, render: (c) => <span className="text-sm font-semibold">{c.repName}</span> },
    { key: "visits", header: "الزيارات", value: (c) => c.visits, hidden: true, render: (c) => <span dir="ltr" className="tabular-nums">{c.visits} / {c.plannedStops || c.visits}</span> },
    { key: "sales", header: "المبيعات", value: (c) => c.salesTotal, hidden: true, render: (c) => <span className="tabular-nums">{money(c.salesTotal)}</span> },
    { key: "exp", header: "المتوقع", value: (c) => c.expectedCash, render: (c) => <span className="tabular-nums">{money(c.expectedCash)}</span> },
    { key: "act", header: "الفعلي", value: (c) => c.actualCash, render: (c) => <b className="tabular-nums">{money(c.actualCash)}</b> },
    {
      key: "var", header: "الفرق", value: (c) => c.cashVariance,
      render: (c) => c.cashVariance === 0 ? <Badge tone="green">مطابق</Badge>
        : <span className={`font-bold tabular-nums ${Math.abs(c.cashVariance) > c.tolerance ? "text-danger" : "text-warning"}`}>{`\u200E${c.cashVariance > 0 ? "+" : "−"}${money(Math.abs(c.cashVariance))}`}</span>,
    },
    { key: "status", header: "الحالة", value: (c) => c.status, render: (c) => <StatusBadge map={closingStatusInfo} value={c.status} /> },
  ];

  return (
    <section className="space-y-5">
      <PageHeader title="الإغلاقات اليومية" breadcrumb={["التتبع الميداني", "الإغلاقات"]} icon={<ClipboardList className="size-5" />}
        subtitle="مطابقة نقد كل مندوب في نهاية يومه؛ الفروق فوق التسامح تُعتمد من مركز الاعتمادات"
        actions={totals.pending > 0 && <Button variant="primary" icon={<ShieldCheck className="size-4" />} onClick={() => open({ key: "gov.approvals", screen: "gov.approvals", title: "مركز الاعتمادات" })}>{totals.pending} بانتظار قرارك</Button>} />
      <div className="grid grid-cols-2 gap-3 lg:grid-cols-3">
        <StatCard label="نقد متوقع (14 يوماً)" value={money(totals.expected)} hint="ر.ي" icon={<Banknote className="size-5" />} />
        <StatCard label="إجمالي العجز" value={money(totals.shortage)} hint="ر.ي" icon={<AlertTriangle className="size-5" />} tone="danger" />
        <StatCard label="بانتظار الاعتماد" value={totals.pending} icon={<Hourglass className="size-5" />} tone="warning" onClick={() => { setStatus("PendingApproval"); setPage(1); }} />
      </div>
      <DataTable columns={columns} rows={rows.slice((page - 1) * 20, page * 20)} rowKey={(c) => c.id} total={rows.length} page={page} pageSize={20} onPageChange={setPage}
        isLoading={list.isPending} error={list.error ? errorMessage(list.error) : null} emptyText="لا إغلاقات في الفترة." exportName="daily-closings"
        filters={<Segmented aria-label="حالة الإغلاق" value={status} onChange={(v) => { setStatus(v); setPage(1); }}
          options={[{ value: "", label: "الكل" }, ...Object.entries(closingStatusInfo).map(([k, v]) => ({ value: k, label: v.label }))]} />} />
    </section>
  );
}

// ============================================================================
// العهد والأصول: لوحة مراحل (طلب ← اعتماد ← تسليم ← تسوية)
// ============================================================================

const stages: { status: CustodyStatus; icon: typeof Hourglass }[] = [
  { status: "PendingApproval", icon: Hourglass },
  { status: "Approved", icon: ShieldCheck },
  { status: "Delivered", icon: Briefcase },
  { status: "Settled", icon: CheckCircle2 },
];

export function CustodyScreen() {
  const { user } = useAuth();
  const [requesting, setRequesting] = useState(false);
  const [settling, setSettling] = useState<CustodyView | null>(null);
  const list = useQuery({ queryKey: ["field", "custodies"], queryFn: () => financeApi.custodies() });
  const deliver = useAction({
    run: ({ id, file }: { id: string; file: File | null }) => financeApi.deliver(id, file),
    success: () => ["سُلّمت العهدة", "صاحبها مسؤول عنها من الآن."],
    failure: "تعذر التسليم",
    invalidate: [["field", "custodies"]],
  });
  const rows = list.data ?? [];
  const rejected = rows.filter((r) => r.status === "Rejected");

  return (
    <section className="space-y-5">
      <PageHeader title="العهد والأصول" breadcrumb={["التتبع الميداني", "العهد"]} icon={<Briefcase className="size-5" />}
        subtitle="سلف نقدية وأصول (أجهزة، طابعات، موازين): طلب يُعتمد بحسب قيمته، ثم تسليم بمحضر، ثم تسوية بمستند (FR-16)"
        actions={can(user, Permissions.field.custodyRequest) && <Button variant="primary" icon={<Plus className="size-4" />} onClick={() => setRequesting(true)}>طلب عهدة</Button>} />
      {list.isPending && <div className="grid grid-cols-1 gap-4 lg:grid-cols-4">{[0, 1, 2, 3].map((k) => <Skeleton key={k} className="h-72 !rounded-xl" />)}</div>}
      <div className="grid grid-cols-1 items-start gap-4 lg:grid-cols-4">
        {stages.map((stage) => {
          const items = rows.filter((r) => r.status === stage.status);
          const info = custodyStatusInfo[stage.status];
          return (
            <div key={stage.status} className="rounded-2xl bg-surface-alt/70 p-3 ring-1 ring-line">
              <div className="mb-3 flex items-center justify-between px-1">
                <p className="flex items-center gap-1.5 text-sm font-bold"><stage.icon className="size-4 text-muted" />{info.label}</p>
                <span className="rounded-full bg-surface px-2 py-0.5 text-xs font-bold tabular-nums ring-1 ring-line">{items.length}</span>
              </div>
              <div className="space-y-2.5">
                {items.map((c, i) => (
                  <article key={c.id} style={stagger(i)} className="stagger rounded-xl bg-surface p-3 shadow-card ring-1 ring-line">
                    <div className="flex items-start justify-between gap-2">
                      <p className="text-sm font-semibold">{c.title}</p>
                      <Badge tone={c.kind === "Cash" ? "blue" : "violet"}>{c.kind === "Cash" ? "نقدية" : "أصل"}</Badge>
                    </div>
                    <p className="mt-1 text-xs text-muted">{c.holderName} · <span dir="ltr" className="whitespace-nowrap font-mono">{c.number}</span></p>
                    <p className="mt-2 text-lg font-black tabular-nums">{money(c.amount)} <span className="text-xs font-normal text-muted">ر.ي</span></p>
                    <ul className="mt-2 space-y-0.5 text-[11px] text-faint">
                      <li>طلبها {c.requestedByName} · {fmtDate(c.requestedAtUtc)}</li>
                      {c.approvedByName && <li>اعتمدها {c.approvedByName}</li>}
                      {c.deliveredByName && <li>سلّمها {c.deliveredByName} · {fmtDate(c.deliveredAtUtc!)} {c.hasDeliveryAttachment && <AttachmentLink kind="CustodyDelivery" id={c.id} />}</li>}
                      {c.settledByName && <li>سوّاها {c.settledByName} · أُعيد {money(c.settledAmount)} {c.hasSettlementAttachment && <AttachmentLink kind="CustodySettlement" id={c.id} />}</li>}
                    </ul>
                    {c.canManage && c.status === "Approved" && <DeliverButton loading={deliver.isPending && deliver.variables?.id === c.id} onDeliver={(file) => deliver.mutate({ id: c.id, file })} />}
                    {c.canManage && c.status === "Delivered" && <Button size="sm" className="mt-2 w-full" icon={<FileCheck2 className="size-3.5" />} onClick={() => setSettling(c)}>تسوية</Button>}
                  </article>
                ))}
                {!list.isPending && items.length === 0 && <p className="py-6 text-center text-xs text-faint">لا شيء</p>}
              </div>
            </div>
          );
        })}
      </div>
      {rejected.length > 0 && (
        <Card>
          <h3 className="mb-2 font-bold">مرفوضة</h3>
          <ul className="divide-y divide-line text-sm">
            {rejected.map((c) => <li key={c.id} className="flex justify-between gap-2 py-2"><span>{c.title} — {c.holderName}</span><span className="text-xs text-danger">«{c.rejectReason}»</span></li>)}
          </ul>
        </Card>
      )}
      <CustodyRequestModal open={requesting} onClose={() => setRequesting(false)} />
      <SettleModal custody={settling} onClose={() => setSettling(null)} />
    </section>
  );
}

function AttachmentLink({ kind, id }: { kind: "CustodyDelivery" | "CustodySettlement"; id: string }) {
  return (
    <button onClick={() => void financeApi.openAttachment(kind, id).catch((e) => toast.error("تعذر الفتح", errorMessage(e)))} className="inline-flex items-center gap-0.5 font-semibold text-primary hover:underline">
      <Paperclip className="size-3" />المحضر
    </button>
  );
}

function DeliverButton({ loading, onDeliver }: { loading: boolean; onDeliver: (file: File | null) => void }) {
  const [file, setFile] = useState<File | null>(null);
  return (
    <div className="mt-2 space-y-1.5">
      <label className="flex cursor-pointer items-center gap-1.5 rounded-lg px-2 py-1.5 text-[11px] text-muted ring-1 ring-dashed ring-line hover:bg-surface-alt">
        <Upload className="size-3.5" />{file ? file.name : "محضر التسليم (اختياري)"}
        <input type="file" accept="image/*,application/pdf" className="sr-only" onChange={(e) => setFile(e.target.files?.[0] ?? null)} />
      </label>
      <Button size="sm" variant="primary" className="w-full" icon={<Briefcase className="size-3.5" />} loading={loading} onClick={() => onDeliver(file)}>تسليم</Button>
    </div>
  );
}

function CustodyRequestModal({ open, onClose }: { open: boolean; onClose: () => void }) {
  const { user } = useAuth();
  const isRep = can(user, Permissions.field.execute);
  const [kind, setKind] = useState<CustodyKind>("Cash");
  const [title, setTitle] = useState("");
  const [amount, setAmount] = useState(0);
  const [holderId, setHolderId] = useState("");
  const reps = useQuery({ queryKey: ["field", "live", "reps"], queryFn: fieldApi.live, enabled: open && !isRep });
  useEffect(() => { if (open) { setKind("Cash"); setTitle(""); setAmount(0); setHolderId(""); } }, [open]);

  const save = useAction({
    run: () => financeApi.requestCustody({ holderId: isRep ? null : holderId, kind, title, amount }),
    success: "أُرسل طلب العهدة للاعتماد",
    failure: "تعذر الطلب",
    invalidate: [["field", "custodies"]],
    onSuccess: () => { onClose(); },
  });

  return (
    <FormModal open={open} onClose={onClose} title="طلب عهدة" submitLabel="إرسال للاعتماد"
      submitting={save.isPending} canSubmit={!(!title.trim() || !amount || (!isRep && !holderId))} onSubmit={() => save.mutate()} submitOnEnter={false}>
      <div className="space-y-4">
        <div className="grid grid-cols-2 gap-2">
          {(["Cash", "Asset"] as CustodyKind[]).map((k) => (
            <button key={k} onClick={() => setKind(k)} className={`flex items-center gap-2 rounded-xl p-3 text-sm font-semibold ring-1 ${kind === k ? "bg-primary-soft text-primary ring-primary" : "ring-line hover:bg-surface-alt"}`}>
              {k === "Cash" ? <Banknote className="size-5" /> : <Briefcase className="size-5" />}{k === "Cash" ? "سلفة نقدية" : "أصل / جهاز"}
            </button>
          ))}
        </div>
        {!isRep && (
          <Field label="صاحب العهدة" required>
            <SelectInput value={holderId} onChange={(e) => setHolderId(e.target.value)} placeholder="اختر مندوباً" options={(reps.data?.reps ?? []).map((r) => ({ value: r.repId, label: r.name }))} />
          </Field>
        )}
        <Field label={kind === "Cash" ? "الغرض" : "الأصل"} required><TextInput value={title} onChange={(e) => setTitle(e.target.value)} placeholder={kind === "Cash" ? "سلفة مصروفات رحلة الحديدة" : "طابعة فواتير محمولة"} /></Field>
        <Field label={kind === "Cash" ? "المبلغ (ريال)" : "قيمة الأصل (ريال)"} required><TextInput type="number" min={0} value={amount || ""} onChange={(e) => setAmount(Number(e.target.value) || 0)} /></Field>
        <p className="text-xs text-muted">المستوى المطلوب للاعتماد يحدده المبلغ (المشرف ← مدير المبيعات ← الإدارة العليا).</p>
      </div>
    </FormModal>
  );
}

function SettleModal({ custody, onClose }: { custody: CustodyView | null; onClose: () => void }) {
  const [returned, setReturned] = useState(0);
  const [note, setNote] = useState("");
  const [file, setFile] = useState<File | null>(null);
  useEffect(() => { if (custody) { setReturned(custody.kind === "Asset" ? custody.amount : 0); setNote(""); setFile(null); } }, [custody]);
  const save = useAction({
    run: () => financeApi.settle(custody!.id, returned, note, file),
    success: "سُوّيت العهدة",
    failure: "تعذر التسوية",
    invalidate: [["field", "custodies"]],
    onSuccess: () => { onClose(); },
  });
  return (
    <FormModal open={!!custody} onClose={onClose} title={`تسوية ${custody?.number ?? ""}`} submitLabel="تأكيد التسوية"
      submitting={save.isPending} onSubmit={() => save.mutate()}>
      {custody && (
        <div className="space-y-4">
          <p className="text-sm">{custody.title} — {custody.holderName} · <b>{money(custody.amount)}</b> ر.ي</p>
          <Field label={custody.kind === "Cash" ? "المبلغ المعاد نقداً" : "القيمة المستردة (حالة الأصل)"} hint={custody.kind === "Cash" ? `المصروف بمستندات = ${money(custody.amount - returned)} ر.ي` : undefined}>
            <TextInput type="number" min={0} max={custody.amount} value={returned} onChange={(e) => setReturned(Math.min(custody.amount, Math.max(0, Number(e.target.value) || 0)))} />
          </Field>
          <Field label="ملاحظة"><TextArea value={note} onChange={(e) => setNote(e.target.value)} placeholder="مستندات الصرف، حالة الأصل عند الاسترداد…" /></Field>
          <label className="flex cursor-pointer items-center gap-2 rounded-lg p-3 text-sm ring-1 ring-dashed ring-line hover:bg-surface-alt">
            <Upload className="size-4 text-muted" />{file ? file.name : "مستند التسوية (اختياري)"}
            <input type="file" accept="image/*,application/pdf" className="sr-only" onChange={(e) => setFile(e.target.files?.[0] ?? null)} />
          </label>
        </div>
      )}
    </FormModal>
  );
}
