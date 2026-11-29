import type { KeyboardEvent, ReactNode } from "react";

export interface SegmentOption<K extends string> {
  value: K;
  label: ReactNode;
  /** عدّاد صغير بجانب العنوان (عدد السجلات في هذا الخيار). */
  count?: number;
}

/**
 * اختيار واحد من خيارات قليلة متجاورة (الكل/مفتوحة/متأخرة، مدة الصلاحية...): أسرع من قائمة منسدلة وكل الخيارات ظاهرة.
 * يعمل بالأسهم كمجموعة أزرار راديو، ويُمرَّر أفقياً على الشاشات الضيقة.
 */
export function Segmented<K extends string>({
  options, value, onChange, size = "md", full, "aria-label": ariaLabel,
}: {
  options: readonly SegmentOption<K>[];
  value: K;
  onChange: (value: K) => void;
  size?: "sm" | "md";
  /** يملأ العرض بخيارات متساوية. */
  full?: boolean;
  "aria-label"?: string;
}) {
  const move = (e: KeyboardEvent<HTMLDivElement>) => {
    // في الواجهة العربية السهم الأيسر هو «التالي»
    const step = e.key === "ArrowLeft" ? 1 : e.key === "ArrowRight" ? -1 : 0;
    if (!step) return;
    e.preventDefault();
    const i = options.findIndex((o) => o.value === value);
    const next = options[(i + step + options.length) % options.length];
    if (!next) return;
    onChange(next.value);
    (e.currentTarget.querySelector<HTMLButtonElement>(`[data-value="${CSS.escape(next.value)}"]`))?.focus();
  };

  return (
    <div role="radiogroup" aria-label={ariaLabel} onKeyDown={move}
      className={`scrollbar-none max-w-full overflow-x-auto rounded-lg bg-surface-alt p-1 ${full ? "flex" : "inline-flex"}`}>
      {options.map((o) => {
        const on = o.value === value;
        return (
          <button key={o.value} type="button" role="radio" aria-checked={on} tabIndex={on ? 0 : -1} data-value={o.value} onClick={() => onChange(o.value)}
            className={`inline-flex shrink-0 items-center justify-center gap-1.5 whitespace-nowrap rounded-md font-medium transition ${full ? "flex-1" : ""} ${size === "sm" ? "px-2.5 py-1 text-xs" : "px-3 py-1.5 text-sm"} ${
              on ? "bg-surface text-fg shadow-sm" : "text-muted hover:text-fg"
            }`}>
            {o.label}
            {o.count !== undefined && (
              <span className={`rounded-full px-1.5 text-[11px] tabular-nums ${on ? "bg-primary-soft text-primary" : "bg-surface text-faint"}`}>{o.count}</span>
            )}
          </button>
        );
      })}
    </div>
  );
}
