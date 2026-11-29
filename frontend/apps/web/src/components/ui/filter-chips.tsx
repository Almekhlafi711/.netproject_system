export interface ChipOption<K extends string> {
  value: K;
  label: string;
  count?: number;
  /** لون الشريحة (شرائح العملاء مثلاً)؛ الافتراضي لون النظام. */
  color?: string;
}

/**
 * رقاقات فلترة بعدد كل خيار (شرائح العملاء، فئات الأصناف): ترى التوزيع وتفلتر بنقرة. الأولى «الكل» دائماً،
 * والخيارات التي عددها صفر لا تُعرض.
 */
export function FilterChips<K extends string>({
  options, value, onChange, allLabel, total,
}: { options: ChipOption<K>[]; value: K | ""; onChange: (value: K | "") => void; allLabel: string; total?: number }) {
  const all: ChipOption<K | "">[] = [{ value: "", label: allLabel, count: total }, ...options.filter((o) => o.count !== 0)];
  return (
    <div className="flex flex-wrap gap-2" role="group" aria-label={allLabel}>
      {all.map((o) => {
        const on = o.value === value;
        const color = o.color ?? "var(--sr-primary)";
        return (
          <button key={o.value || "all"} type="button" aria-pressed={on} onClick={() => onChange(o.value)}
            className={`flex items-center gap-2 rounded-full px-3.5 py-1.5 text-sm transition ${on ? "font-bold text-white shadow-card" : "bg-surface text-muted ring-1 ring-line hover:text-fg"}`}
            style={on ? { background: color } : undefined}>
            {!on && o.color && <span className="size-2 rounded-full" style={{ background: o.color }} />}
            {o.label}
            {o.count !== undefined && <span className={`rounded-full px-1.5 text-xs tabular-nums ${on ? "bg-white/20" : "bg-surface-alt"}`}>{o.count}</span>}
          </button>
        );
      })}
    </div>
  );
}
