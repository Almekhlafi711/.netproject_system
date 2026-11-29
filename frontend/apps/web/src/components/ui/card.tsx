import type { CSSProperties, ReactNode } from "react";
import { Sparkline } from "./charts";
import { CountUp } from "./motion";

export function Card({ children, className = "", padded = true, style }: { children: ReactNode; className?: string; padded?: boolean; style?: CSSProperties }) {
  return <div style={style} className={`rounded-xl bg-surface shadow-card ring-1 ring-line ${padded ? "p-5" : ""} ${className}`}>{children}</div>;
}

type Tone = "primary" | "success" | "warning" | "danger" | "info";

const sparkColors: Record<Tone, string> = {
  primary: "var(--sr-primary)",
  success: "var(--sr-success)",
  warning: "var(--sr-warning)",
  danger: "var(--sr-danger)",
  info: "var(--sr-info)",
};

/** لون النص لكل نغمة (أيقونة المؤشر الصغيرة ولون قيمته عند التنبيه). */
const toneText: Record<Tone, string> = {
  primary: "text-primary",
  success: "text-success",
  warning: "text-warning",
  danger: "text-danger",
  info: "text-info",
};

/**
 * بطاقة مؤشر بترتيب هادئ: عنوان صغير بأيقونته، ثم الرقم بارزاً، ثم تلميح، ومنحنى صغير اختياري لاتجاه القيمة.
 * الرقم يعدّ تصاعدياً سريعاً عند ظهوره. تُستخدم أعلى الشاشات ولوحات المعلومات.
 */
export function StatCard({
  label, value, hint, icon, tone = "primary", onClick, spark, className = "", style,
}: {
  label: string; value: ReactNode; hint?: string; icon?: ReactNode; tone?: Tone; onClick?: () => void;
  spark?: number[]; className?: string; style?: CSSProperties;
}) {
  const Tag = onClick ? "button" : "div";
  return (
    <Tag
      onClick={onClick}
      style={style}
      className={`group relative flex min-w-0 flex-col gap-1 overflow-hidden rounded-xl bg-surface px-3.5 py-3 text-start sm:gap-1.5 sm:px-5 sm:py-4 shadow-card ring-1 ring-line ${onClick ? "lift cursor-pointer hover:ring-line-strong" : ""} ${className}`}
    >
      <span className="flex items-center gap-2 text-xs font-semibold text-muted">
        {icon && <span className={`inline-flex shrink-0 [&>svg]:size-4 ${toneText[tone]}`}>{icon}</span>}
        <span className="truncate">{label}</span>
      </span>
      <span className="block truncate text-lg font-bold leading-tight tabular-nums text-fg sm:text-[1.375rem]">{typeof value === "number" ? <CountUp value={value} /> : value}</span>
      {hint && <span className="block truncate text-xs text-faint">{hint}</span>}
      {spark && spark.length > 1 && (
        <span className="-mx-3.5 -mb-3 mt-1 block opacity-80 sm:-mx-5 sm:-mb-4 transition-opacity group-hover:opacity-100">
          <Sparkline data={spark} color={sparkColors[tone]} />
        </span>
      )}
    </Tag>
  );
}

/** حالة فارغة/خطأ موحدة لكل الشاشات. */
export function EmptyState({ icon, title, description, action }: { icon?: ReactNode; title: string; description?: string; action?: ReactNode }) {
  return (
    <div className="flex flex-col items-center justify-center gap-3 px-6 py-12 text-center">
      {icon && <span className="grid size-12 place-items-center rounded-full bg-surface-alt text-faint">{icon}</span>}
      <div>
        <p className="text-base font-semibold text-fg">{title}</p>
        {description && <p className="mt-1 text-sm text-muted">{description}</p>}
      </div>
      {action}
    </div>
  );
}
