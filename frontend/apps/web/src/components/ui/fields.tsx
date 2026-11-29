import { forwardRef, useId, type InputHTMLAttributes, type ReactNode, type SelectHTMLAttributes, type TextareaHTMLAttributes } from "react";
import { toLatinDigits } from "../../lib/format";
import { DateInput, TimeInput } from "./date-picker";

/** حقل نموذج موحد: عنوان، مدخل، تلميح، ورسالة الخطأ تحته. */
export function Field({
  label, error, hint, children, required,
}: { label: string; error?: string; hint?: string; children: ReactNode; required?: boolean }) {
  return (
    <label className="block space-y-1.5">
      <span className="text-sm font-medium text-fg">
        {label}
        {required && <span className="ms-0.5 text-danger" aria-hidden>*</span>}
      </span>
      {children}
      {hint && !error && <span className="block text-xs text-faint">{hint}</span>}
      {error && <span role="alert" className="block text-xs font-medium text-danger">{error}</span>}
    </label>
  );
}

export const inputClass =
  "w-full rounded-lg border border-line-strong bg-surface px-3 py-[7px] text-sm text-fg outline-none transition placeholder:text-faint hover:border-faint focus:border-primary focus:ring-[3px] focus:ring-primary/15 disabled:bg-surface-alt disabled:text-muted";

/**
 * حقل نص موحد. الأنواع الرقمية والزمنية تُحوَّل لحقول المنصة لتبقى الأرقام لاتينية في كل متصفح ونظام:
 * - number: حقل نصي بلوحة أرقام (inputMode)، يحوّل الأرقام الهندية المكتوبة إلى لاتينية، والأسهم تزيد وتنقص بالخطوة.
 * - date / time: تقويم وقائمة أوقات خاصة (date-picker.tsx) بدل حقول المتصفح التي تتبع لغة النظام.
 */
export const TextInput = forwardRef<HTMLInputElement, InputHTMLAttributes<HTMLInputElement>>(function TextInput(props, ref) {
  if (props.type === "date") return <DateInput {...props} />;
  if (props.type === "time") return <TimeInput {...props} />;
  if (props.type === "number" || props.type === "tel") return <NumericInput ref={ref} {...props} />;
  return <input ref={ref} {...props} className={`${inputClass} ${props.className ?? ""}`} />;
});

const NumericInput = forwardRef<HTMLInputElement, InputHTMLAttributes<HTMLInputElement>>(function NumericInput({ type, min, max, step, onChange, onKeyDown, className, ...props }, ref) {
  const numeric = type === "number";
  const clamp = (n: number) => Math.min(max === undefined ? Infinity : Number(max), Math.max(min === undefined ? -Infinity : Number(min), n));
  return (
    <input
      ref={ref}
      {...props}
      type={numeric ? "text" : "tel"}
      lang="en"
      inputMode={numeric ? (String(step ?? "").includes(".") || Number(step) < 1 ? "decimal" : "numeric") : "tel"}
      autoComplete={props.autoComplete ?? "off"}
      onChange={(e) => {
        const latin = toLatinDigits(e.target.value);
        const v = numeric ? latin.replace(/[^\d.-]/g, "") : latin;
        if (v !== e.target.value) e.target.value = v;
        onChange?.(e);
      }}
      onKeyDown={(e) => {
        onKeyDown?.(e);
        if (!numeric || (e.key !== "ArrowUp" && e.key !== "ArrowDown")) return;
        e.preventDefault();
        const by = Number(step) || 1;
        const next = clamp((Number(e.currentTarget.value) || 0) + (e.key === "ArrowUp" ? by : -by));
        const setter = Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, "value")!.set!;
        setter.call(e.currentTarget, String(Math.round(next * 1e6) / 1e6));
        e.currentTarget.dispatchEvent(new Event("input", { bubbles: true }));
      }}
      className={`${inputClass} font-mono tabular-nums ${className ?? ""}`}
    />
  );
});

export const TextArea = forwardRef<HTMLTextAreaElement, TextareaHTMLAttributes<HTMLTextAreaElement>>(function TextArea(props, ref) {
  return <textarea ref={ref} rows={3} {...props} className={`${inputClass} resize-y ${props.className ?? ""}`} />;
});

export const SelectInput = forwardRef<HTMLSelectElement, SelectHTMLAttributes<HTMLSelectElement> & { options: { value: string; label: string }[]; placeholder?: string }>(
  function SelectInput({ options, placeholder, ...props }, ref) {
    return (
      <select ref={ref} {...props} className={`${inputClass} ${props.className ?? ""}`}>
        {placeholder !== undefined && <option value="">{placeholder}</option>}
        {options.map((o) => (
          <option key={o.value} value={o.value}>{o.label}</option>
        ))}
      </select>
    );
  },
);

/** حقل بحث بأيقونة. */
export function SearchInput({ value, onChange, placeholder = "بحث…", onSubmit }: { value: string; onChange: (v: string) => void; placeholder?: string; onSubmit?: () => void }) {
  const id = useId();
  return (
    <div className="relative">
      <label htmlFor={id} className="sr-only">{placeholder}</label>
      <svg aria-hidden viewBox="0 0 24 24" className="pointer-events-none absolute start-3 top-1/2 size-4 -translate-y-1/2 text-faint" fill="none" stroke="currentColor" strokeWidth="2"><circle cx="11" cy="11" r="7" /><path d="m20 20-3.5-3.5" /></svg>
      <input
        id={id}
        value={value}
        onChange={(e) => onChange(e.target.value)}
        onKeyDown={(e) => {
          if (e.key !== "Enter" || !onSubmit) return;
          // البحث يُنفَّذ هنا ولا يصل Enter إلى نموذج يحتوي الحقل فيرسله
          e.preventDefault();
          onSubmit();
        }}
        placeholder={placeholder}
        className={`${inputClass} ps-9`}
      />
    </div>
  );
}

export type BadgeTone = "green" | "red" | "amber" | "slate" | "blue" | "violet";

/** وصف حالة كما تعرّفه كل وحدة في ملف الـ api الخاص بها (المسودة، المرحّلة...). */
export interface StatusInfo {
  label: string;
  tone: BadgeTone;
}

const badgeTones: Record<BadgeTone, string> = {
  green: "bg-success-soft text-success",
  red: "bg-danger-soft text-danger",
  amber: "bg-warning-soft text-warning",
  slate: "bg-surface-alt text-muted",
  blue: "bg-info-soft text-info",
  violet: "bg-violet-500/10 text-violet-500",
};

/** رقاقة حالة ملونة. */
export function Badge({ tone = "slate", children, dot }: { tone?: BadgeTone; children: ReactNode; dot?: boolean }) {
  return (
    <span className={`inline-flex items-center gap-1.5 rounded-full px-2.5 py-0.5 text-xs font-semibold whitespace-nowrap ${badgeTones[tone]}`}>
      {dot && <span className="size-1.5 rounded-full bg-current" />}
      {children}
    </span>
  );
}

/** رقاقة حالة من خريطة حالات الوحدة: <StatusBadge map={invoiceStatusInfo} value={invoice.status} />. */
export function StatusBadge<K extends string>({ map, value, dot = true }: { map: Record<K, StatusInfo>; value: K; dot?: boolean }) {
  const info = map[value];
  return info ? <Badge tone={info.tone} dot={dot}>{info.label}</Badge> : <Badge>{value}</Badge>;
}
