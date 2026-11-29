import type { ReactNode } from "react";

// ============================================================================
// عرض التفاصيل الموحد (لوحات العرض ونوافذ السجل): قائمة «عنوان: قيمة» في شبكة، وأقسام بعناوينها، وملخص
// مالي بسطر إجمالي، ومؤشر صغير. القيم الفارغة لا تُعرض أصلاً: الشاشة تُظهر ما يلزم فقط، لا صفوف «—».
// ============================================================================

export interface DetailItem {
  label: string;
  value: ReactNode;
  /** يمتد على عرض الشبكة (ملاحظات، عنوان). */
  wide?: boolean;
  /** رقم مستند أو رمز: خط ثابت واتجاه من اليسار. */
  mono?: boolean;
  hint?: ReactNode;
}

const isEmpty = (v: ReactNode) => v === null || v === undefined || v === false || v === "";

/** قائمة «عنوان: قيمة». العناصر الفارغة (أو false لعنصر مشروط) تُحذف. */
export function DetailList({ items, columns = 2 }: { items: (DetailItem | false | null | undefined)[]; columns?: 1 | 2 | 3 }) {
  const shown = items.filter((i): i is DetailItem => !!i && !isEmpty(i.value));
  if (shown.length === 0) return null;
  const grid = columns === 1 ? "" : columns === 3 ? "sm:grid-cols-2 lg:grid-cols-3" : "sm:grid-cols-2";
  return (
    <dl className={`grid grid-cols-1 gap-x-6 gap-y-3.5 ${grid}`}>
      {shown.map((i) => (
        <div key={i.label} className={`min-w-0 ${i.wide ? "sm:col-span-full" : ""}`}>
          <dt className="text-xs text-muted">{i.label}</dt>
          <dd className="mt-0.5 break-words text-sm font-medium text-fg">
            {i.mono ? <span dir="ltr" className="whitespace-nowrap font-mono text-[13px]">{i.value}</span> : i.value}
          </dd>
          {i.hint && <dd className="text-[11px] text-faint">{i.hint}</dd>}
        </div>
      ))}
    </dl>
  );
}

/**
 * قسم في عرض التفاصيل أو الإعدادات: عنوان بأيقونة وتلميح، وإجراء اختياري في الجهة المقابلة.
 * card: داخل بطاقة مستقلة (أقسام صفحة الإعدادات مثلاً). نفس شكل عناوين أقسام النماذج (FormSection).
 */
export function Section({
  title, icon, hint, action, children, className = "", card,
}: { title: string; icon?: ReactNode; hint?: ReactNode; action?: ReactNode; children: ReactNode; className?: string; card?: boolean }) {
  return (
    <section className={`space-y-3 ${card ? "rounded-xl bg-surface p-5 shadow-card ring-1 ring-line" : ""} ${className}`}>
      <div className="flex items-start justify-between gap-3">
        <div className="flex min-w-0 items-start gap-2.5">
          {icon && <span className="grid size-8 shrink-0 place-items-center rounded-lg bg-primary-soft text-primary [&>svg]:size-4" aria-hidden>{icon}</span>}
          <div className="min-w-0">
            <h3 className="font-bold text-fg">{title}</h3>
            {hint && <p className="text-xs text-muted">{hint}</p>}
          </div>
        </div>
        {action}
      </div>
      {children}
    </section>
  );
}

type Tone = "danger" | "success" | "warning" | "muted";
const toneText: Record<Tone, string> = { danger: "text-danger", success: "text-success", warning: "text-warning", muted: "text-muted" };

export interface SummaryRow {
  label: ReactNode;
  value: ReactNode;
  tone?: Tone;
  /** سطر الإجمالي: خط فاصل فوقه وخط عريض. */
  total?: boolean;
}

/** ملخص مالي بأسطر «البند ... القيمة» ينتهي غالباً بسطر إجمالي (الفاتورة، الإغلاق، الربحية). */
export function SummaryList({ rows, className = "" }: { rows: (SummaryRow | false | null | undefined)[]; className?: string }) {
  return (
    <dl className={`space-y-1.5 text-sm ${className}`}>
      {rows.filter((r): r is SummaryRow => !!r).map((r, i) => (
        <div key={i} className={`flex items-baseline justify-between gap-3 ${r.total ? "mt-2 border-t border-line pt-2 text-base font-bold" : ""}`}>
          <dt className={r.total ? "text-fg" : "text-muted"}>{r.label}</dt>
          <dd className={`tabular-nums ${r.tone ? toneText[r.tone] : "text-fg"}`}>{r.value}</dd>
        </div>
      ))}
    </dl>
  );
}

/** مؤشر صغير داخل بطاقة أو لوحة (أصغر من StatCard): عنوان، رقم، وسطر تفصيل. */
export function MiniStat({ label, value, sub, tone }: { label: string; value: ReactNode; sub?: ReactNode; tone?: Tone }) {
  return (
    <div className="min-w-0 rounded-lg bg-surface p-3 ring-1 ring-line">
      <p className="truncate text-xs text-muted">{label}</p>
      <p className={`mt-0.5 truncate text-lg font-bold tabular-nums ${tone ? toneText[tone] : "text-fg"}`}>{value}</p>
      {sub && <p className="truncate text-[11px] text-faint">{sub}</p>}
    </div>
  );
}
