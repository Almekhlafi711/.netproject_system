import { useEffect, useMemo, useState } from "react";
import { useAction } from "../../lib/use-action";
import { useQuery } from "@tanstack/react-query";
import { Check, ChevronLeft, ChevronRight, Copy, Crosshair, Package, Pencil, Plus, Target as TargetIcon, Trash2, TrendingUp, Users } from "lucide-react";
import { can, Permissions } from "@smartrep/shared";
import { useAuth } from "../../lib/auth";
import { FormModal } from "../../components/ui/form-modal";
import { Button } from "../../components/ui/button";
import { Card, EmptyState, StatCard } from "../../components/ui/card";
import { Badge, Field, SelectInput, TextInput } from "../../components/ui/fields";
import { Modal } from "../../components/ui/overlay";
import { PageHeader } from "../../components/ui/page-header";
import { Skeleton, stagger } from "../../components/ui/motion";
import { initials } from "../messages/messages-api";
import { catalogApi, money } from "../catalog/catalog-api";
import { customersApi } from "../customers/customers-api";
import { planningApi, type Target } from "./planning-api";
import { LOCALE } from "../../lib/format";

const mixColors = ["#2f6fa8", "#0f766e", "#7c3aed", "#c2410c", "#b45309", "#475569", "#db2777", "#0891b2"];

const monthKey = (d: Date) => `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-01`;
const shiftMonth = (key: string, delta: number) => {
  const [y, m] = key.split("-").map(Number);
  return monthKey(new Date(y!, m! - 1 + delta, 1));
};
const monthLabel = (key: string) => {
  const [y, m] = key.split("-").map(Number);
  return new Date(y!, m! - 1, 1).toLocaleDateString(LOCALE, { month: "long", year: "numeric" });
};

/**
 * الأهداف (FR-08): هدف شهري لكل مندوب بالقيمة والكمية موزعاً على فئات المنتجات (المزيج).
 * شريط المزيج الملون يُظهر بنظرة إن كان الهدف متوازناً أم يميل لفئة واحدة.
 * الإنجاز من الفواتير المرحّلة بالقيمة والكمية والمزيج، مقابل وتيرة الشهر (نسبة أيام العمل المنقضية).
 */
export function TargetsScreen() {
  const { user } = useAuth();
  const canManage = can(user, Permissions.planning.targetsManage);
  const [month, setMonth] = useState(monthKey(new Date()));
  const [editing, setEditing] = useState<Target | { repId: string } | null>(null);
  const [copying, setCopying] = useState(false);

  const targets = useQuery({ queryKey: ["planning", "targets", month], queryFn: () => planningApi.targets(month) });
  const reps = useQuery({ queryKey: ["crm", "reps"], queryFn: customersApi.reps, enabled: canManage });

  const approve = useAction({
    run: (id: string) => planningApi.approveTarget(id),
    success: () => ["اعتُمد الهدف", "أصبح ظاهراً للمندوب في تطبيقه."],
    failure: "تعذر الاعتماد",
    invalidate: [["planning", "targets"]],
  });

  const list = useMemo(() => targets.data ?? [], [targets.data]);
  const withoutTarget = (reps.data ?? []).filter((r) => !list.some((t) => t.repId === r.repId));
  const totals = useMemo(() => ({
    amount: list.reduce((s, t) => s + t.amountTarget, 0),
    quantity: list.reduce((s, t) => s + t.quantityTarget, 0),
    approved: list.filter((t) => t.status === "Approved").length,
    actual: list.reduce((s, t) => s + (t.progress?.actualAmount ?? 0), 0),
    onPace: list.filter((t) => t.progress && t.progress.mixAchievement >= t.progress.pace).length,
  }), [list]);
  const pace = list.find((t) => t.progress)?.progress?.pace ?? 0;

  // لون ثابت لكل فئة عبر كل البطاقات
  const categories = useMemo(() => [...new Set(list.flatMap((t) => t.lines.map((l) => l.category)))], [list]);
  const colorOf = (c: string) => mixColors[categories.indexOf(c) % mixColors.length]!;

  return (
    <section className="space-y-5">
      <PageHeader title="الأهداف" breadcrumb={["التخطيط", "الأهداف"]} icon={<TargetIcon className="size-5" />}
        subtitle="أهداف شهرية بالقيمة والكمية مربوطة بمزيج المنتجات"
        actions={canManage && <>
          <Button icon={<Copy className="size-4" />} onClick={() => setCopying(true)}>نسخ الشهر الماضي</Button>
          <Button variant="primary" icon={<Plus className="size-4" />} disabled={!withoutTarget.length} onClick={() => setEditing({ repId: withoutTarget[0]!.repId })}>هدف جديد</Button>
        </>} />

      <div className="flex items-center gap-2">
        <div className="flex items-center gap-1 rounded-xl bg-surface p-1 shadow-card ring-1 ring-line">
          <button onClick={() => setMonth(shiftMonth(month, -1))} className="rounded-lg p-2 hover:bg-surface-alt" aria-label="الشهر السابق"><ChevronRight className="size-4" /></button>
          <span className="min-w-36 text-center text-sm font-bold">{monthLabel(month)}</span>
          <button onClick={() => setMonth(shiftMonth(month, 1))} className="rounded-lg p-2 hover:bg-surface-alt" aria-label="الشهر التالي"><ChevronLeft className="size-4" /></button>
        </div>
      </div>

      <div className="grid grid-cols-2 gap-3 xl:grid-cols-4">
        <StatCard className="stagger" style={stagger(0)} label="المحقق من الأهداف بالقيمة" value={money(totals.actual)} hint={`من ${money(totals.amount)} · ${totals.amount ? Math.round((totals.actual / totals.amount) * 100) : 0}% · وتيرة الشهر ${pace}%`} icon={<TrendingUp className="size-5" />} tone="info" />
        <StatCard className="stagger" style={stagger(1)} label="على وتيرة الشهر بالمزيج" value={totals.onPace} hint={`من ${list.length} مندوب`} icon={<Package className="size-5" />} tone={totals.onPace < list.length ? "warning" : "success"} />
        <StatCard className="stagger" style={stagger(2)} label="أهداف معتمدة" value={totals.approved} hint={`من ${list.length}`} icon={<Check className="size-5" />} tone="success" />
        <StatCard className="stagger" style={stagger(3)} label="مناديب بلا هدف" value={canManage ? withoutTarget.length : 0} hint={canManage ? "انقر «هدف جديد»" : undefined} icon={<Users className="size-5" />} tone={withoutTarget.length ? "warning" : "success"} />
      </div>

      {targets.isPending && <div className="grid grid-cols-1 gap-4 lg:grid-cols-2">{[0, 1].map((k) => <Skeleton key={k} className="h-72 !rounded-xl" />)}</div>}
      {!targets.isPending && list.length === 0 && (
        <Card><EmptyState icon={<Crosshair className="size-6" />} title={`لا أهداف لشهر ${monthLabel(month)}`} description={canManage ? "أنشئ هدفاً لكل مندوب، أو انسخ أهداف الشهر الماضي بنسبة نمو." : undefined} /></Card>
      )}

      <div className="grid grid-cols-1 gap-4 lg:grid-cols-2">
        {list.map((t, k) => (
          <article key={t.id} style={stagger(k)} className="stagger lift rounded-xl bg-surface p-5 shadow-card ring-1 ring-line">
            <div className="flex items-start justify-between gap-3">
              <div className="flex items-center gap-3">
                <span className="grid size-11 place-items-center rounded-full bg-primary-soft text-sm font-bold text-primary">{initials(t.repName)}</span>
                <div>
                  <h3 className="font-bold">{t.repName}</h3>
                  <p className="text-xs text-muted">وضعه {t.setByName}{t.approvedByName && ` · اعتمده ${t.approvedByName}`}</p>
                </div>
              </div>
              {t.status === "Approved" ? <Badge tone="green" dot>معتمد</Badge> : <Badge tone="amber" dot>مسودة</Badge>}
            </div>

            <div className="mt-4 grid grid-cols-2 gap-3">
              <div className="rounded-lg bg-surface-alt p-3">
                <p className="text-xs text-muted">الهدف بالقيمة</p>
                <p className="text-lg font-bold tabular-nums">{money(t.amountTarget)}</p>
                {t.progress && <p className="text-[11px] text-muted">المحقق <b className="tabular-nums text-fg">{money(t.progress.actualAmount)}</b></p>}
              </div>
              <div className="rounded-lg bg-surface-alt p-3">
                <p className="text-xs text-muted">الهدف بالكمية</p>
                <p className="text-lg font-bold tabular-nums">{t.quantityTarget.toLocaleString("en-US")}</p>
                {t.progress && <p className="text-[11px] text-muted">المحقق <b className="tabular-nums text-fg">{t.progress.actualQuantity.toLocaleString("en-US")}</b></p>}
              </div>
            </div>

            {t.progress && (
              <div className="mt-4 space-y-2">
                <ProgressRow label="الإنجاز بالقيمة" value={t.progress.amountAchievement} pace={t.progress.pace} />
                <ProgressRow label="الإنجاز بالكمية" value={t.progress.quantityAchievement} pace={t.progress.pace} />
                <ProgressRow label="الإنجاز بالمزيج" value={t.progress.mixAchievement} pace={t.progress.pace} strong />
                <MixGap target={t} />

              </div>
            )}

            {/* شريط المزيج: كل فئة بنسبتها من القيمة */}
            <div className="mt-4">
              <p className="mb-1.5 text-xs font-semibold text-muted">مزيج المنتجات</p>
              <div className="flex h-3 overflow-hidden rounded-full bg-surface-alt">
                {t.lines.map((l) => <span key={l.category} title={`${l.category}: ${l.sharePercent}%`} className="h-full transition-[width] duration-700" style={{ width: `${l.sharePercent}%`, background: colorOf(l.category) }} />)}
              </div>
              <ul className="mt-2 grid grid-cols-2 gap-x-4 gap-y-1 text-xs">
                {t.lines.map((l) => (
                  <li key={l.category} className="flex items-center gap-1.5" title={t.progress ? `${l.category}: المحقق ${money(l.actualAmount)} من ${money(l.amount)}` : undefined}>
                    <span className="size-2 rounded-full" style={{ background: colorOf(l.category) }} />
                    <span className="flex-1 truncate text-muted">{l.category} <span className="text-faint">({l.sharePercent}%)</span></span>
                    {t.progress
                      ? <b className={`tabular-nums ${l.achievement >= t.progress.pace ? "text-success" : l.achievement < t.progress.pace * 0.6 ? "text-danger" : "text-warning"}`}>{Math.round(l.achievement)}%</b>
                      : <b className="tabular-nums">{l.sharePercent}%</b>}
                  </li>
                ))}
              </ul>
              {t.progress && t.progress.offTargetSales > 0 && (
                <p className="mt-2 text-[11px] text-faint">ومبيعات خارج فئات الهدف {money(t.progress.offTargetSales)} لا تُحسب في إنجاز المزيج.</p>
              )}
            </div>

            {(t.canEdit || t.canApprove) && (
              <div className="mt-3 flex gap-2">
                {t.canEdit && <Button size="sm" icon={<Pencil className="size-3.5" />} onClick={() => setEditing(t)}>تعديل</Button>}
                {t.canApprove && <Button size="sm" variant="primary" icon={<Check className="size-3.5" />} loading={approve.isPending} onClick={() => approve.mutate(t.id)}>اعتماد</Button>}
              </div>
            )}
          </article>
        ))}
      </div>

      <TargetModal state={editing} month={month} reps={editing && "id" in editing ? [] : withoutTarget} onClose={() => setEditing(null)} />
      <CopyModal open={copying} month={month} onClose={() => setCopying(false)} />
    </section>
  );
}

function TargetModal({ state, month, reps, onClose }: { state: Target | { repId: string } | null; month: string; reps: { repId: string; name: string }[]; onClose: () => void }) {
  const categories = useQuery({ queryKey: ["catalog", "categories"], queryFn: catalogApi.categories, enabled: !!state });
  const [repId, setRepId] = useState("");
  const [lines, setLines] = useState<{ category: string; amount: number; quantity: number }[]>([]);
  const isEdit = !!state && "id" in state;

  useEffect(() => {
    if (!state) return;
    setRepId(state.repId);
    setLines(isEdit ? (state as Target).lines.map((l) => ({ category: l.category, amount: l.amount, quantity: l.quantity })) : []);
  }, [state, isEdit]);

  // عند فتح هدف جديد: سطر لكل فئة منتجات تلقائياً
  useEffect(() => {
    if (state && !isEdit && lines.length === 0 && categories.data?.length) {
      setLines(categories.data.map((c) => ({ category: c.name, amount: 0, quantity: 0 })));
    }
  }, [state, isEdit, categories.data, lines.length]);

  const total = lines.reduce((s, l) => s + (Number(l.amount) || 0), 0);
  const save = useAction({
    run: () => planningApi.saveTarget({ repId, month, mix: lines.filter((l) => Number(l.amount) > 0).map((l) => ({ ...l, amount: Number(l.amount), quantity: Number(l.quantity) })) }),
    success: () => ["حُفظ الهدف", "مسودة بانتظار اعتماد مستخدم آخر (BR-02)."],
    failure: "تعذر الحفظ",
    invalidate: [["planning", "targets"]],
    onSuccess: () => { onClose(); },
  });

  const set = (i: number, key: "category" | "amount" | "quantity", v: string | number) => setLines((ls) => ls.map((l, k) => (k === i ? { ...l, [key]: v } : l)));

  return (
    <Modal open={!!state} onClose={onClose} size="lg" title={isEdit ? `هدف ${(state as Target).repName}` : `هدف جديد — ${monthLabel(month)}`}
      footer={<>
        <span className="me-auto text-sm">الإجمالي: <b className="tabular-nums">{money(total)}</b> ر.ي</span>
        <Button onClick={onClose}>إلغاء</Button>
        <Button variant="primary" loading={save.isPending} disabled={!repId || total <= 0} onClick={() => save.mutate()}>حفظ</Button>
      </>}>
      <div className="space-y-4">
        {!isEdit && (
          <Field label="المندوب" required>
            <SelectInput value={repId} onChange={(e) => setRepId(e.target.value)} options={reps.map((r) => ({ value: r.repId, label: r.name }))} />
          </Field>
        )}
        <p className="text-sm text-muted">وزّع الهدف على فئات المنتجات. الإجمالي = مجموع الفئات، والفئة بقيمة صفر لا تُحفظ.</p>
        <div className="space-y-2">
          {lines.map((l, i) => (
            <div key={i} className="grid grid-cols-[1fr_9rem_7rem_auto] items-center gap-2">
              <TextInput list="target-categories" value={l.category} onChange={(e) => set(i, "category", e.target.value)} aria-label="الفئة" />
              <TextInput dir="ltr" type="number" min={0} step={10000} value={l.amount} onChange={(e) => set(i, "amount", e.target.value)} aria-label="القيمة" placeholder="القيمة" />
              <TextInput dir="ltr" type="number" min={0} value={l.quantity} onChange={(e) => set(i, "quantity", e.target.value)} aria-label="الكمية" placeholder="الكمية" />
              <Button variant="ghost" size="sm" aria-label="حذف" icon={<Trash2 className="size-4" />} onClick={() => setLines((ls) => ls.filter((_, k) => k !== i))} />
            </div>
          ))}
          <datalist id="target-categories">{categories.data?.map((c) => <option key={c.name} value={c.name} />)}</datalist>
          <Button size="sm" icon={<Plus className="size-3.5" />} onClick={() => setLines((ls) => [...ls, { category: "", amount: 0, quantity: 0 }])}>فئة</Button>
        </div>
      </div>
    </Modal>
  );
}

function CopyModal({ open, month, onClose }: { open: boolean; month: string; onClose: () => void }) {
  const [growth, setGrowth] = useState(5);
  const copy = useAction({
    run: () => planningApi.copyTargets(month, growth),
    success: (count) => [count ? `نُسخ ${count} هدفاً كمسودات` : "لا أهداف للنسخ", count ? "راجعها ثم اعتمدها." : "لا أهداف في الشهر الماضي لمناديب بلا هدف هذا الشهر."],
    failure: "تعذر النسخ",
    invalidate: [["planning", "targets"]],
    onSuccess: () => { onClose(); },
  });

  return (
    <FormModal open={open} onClose={onClose} title={`نسخ أهداف ${monthLabel(shiftMonth(month, -1))}`} submitLabel="نسخ"
      submitting={copy.isPending} onSubmit={() => copy.mutate()}>
      <div className="space-y-3">
        <p className="text-sm text-muted">تُنسخ أهداف كل مندوب ليس له هدف في {monthLabel(month)}، مضروبة في نسبة النمو، كمسودات تحتاج اعتماداً.</p>
        <Field label="نسبة النمو %"><TextInput dir="ltr" type="number" step="0.5" value={growth} onChange={(e) => setGrowth(Number(e.target.value))} /></Field>
      </div>
    </FormModal>
  );
}

/** شريط إنجاز مع علامة وتيرة الشهر: المطلوب حتى اليوم لو سار بالتساوي على أيام العمل. */
function ProgressRow({ label, value, pace, strong }: { label: string; value: number; pace: number; strong?: boolean }) {
  const tone = value >= pace ? "bg-success" : value >= pace * 0.8 ? "bg-warning" : "bg-danger";
  return (
    <div>
      <div className="mb-1 flex justify-between text-xs">
        <span className={strong ? "font-semibold" : "text-muted"}>{label}</span>
        <span className="tabular-nums"><b>{Math.round(value)}%</b> <span className="text-faint">· الوتيرة {Math.round(pace)}%</span></span>
      </div>
      <div className="relative h-2 overflow-hidden rounded-full bg-surface-alt">
        <div className={`h-full rounded-full transition-[width] duration-500 ${tone}`} style={{ width: `${Math.min(100, value)}%` }} />
        {pace > 0 && pace < 100 && <span className="absolute inset-y-0 w-0.5 bg-fg/50" style={{ insetInlineStart: `${pace}%` }} title={`وتيرة الشهر ${Math.round(pace)}%`} />}
      </div>
    </div>
  );
}

/**
 * التحايل على الهدف: القيمة تتقدم والمزيج متأخر — يحقق رقمه من فئات بعينها ويترك فئات من هدفه دون الوتيرة.
 * المقارنة بالقيمة بحد أقصى 100% لأن تجاوز الهدف في كل الفئات ليس تحايلاً.
 */
function MixGap({ target: t }: { target: Target }) {
  const p = t.progress;
  if (!p) return null;
  const gap = Math.min(p.amountAchievement, 100) - p.mixAchievement;
  const lagging = t.lines.filter((l) => l.achievement < p.pace * 0.8);
  if (gap < 10 || lagging.length === 0) return null;
  return (
    <p className="rounded-md bg-warning-soft px-2.5 py-1.5 text-[11px] leading-5 text-warning">
      يحقق رقمه من فئات بعينها: الإنجاز بالقيمة يسبق المزيج بـ {Math.round(gap)} نقطة، ومتأخر في {lagging.map((l) => `${l.category} (${Math.round(l.achievement)}%)`).join("، ")}.
    </p>
  );
}
