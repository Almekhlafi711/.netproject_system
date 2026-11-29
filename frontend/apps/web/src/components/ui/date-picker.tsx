import { useEffect, useId, useMemo, useRef, useState, type InputHTMLAttributes, type KeyboardEvent } from "react";
import { CalendarDays, ChevronLeft, ChevronRight, Clock } from "lucide-react";
import { fmtMonth, fromIso, LOCALE, toIso, toLatinDigits } from "../../lib/format";

/**
 * حقول التاريخ والوقت الخاصة بالمنصة. الحقول الأصلية للمتصفح تتبع لغة نظام التشغيل، فتظهر بأرقام هندية
 * على ويندوز العربي، وتختلف من متصفح لآخر. هنا:
 * - الأرقام لاتينية دائماً، والشهور عربية، والأسبوع يبدأ السبت والجمعة عطلة (كما في اليمن).
 * - التقويم يُعرض بـ Popover API في الطبقة العليا (top layer)، فيظهر فوق النوافذ المنبثقة ولا يُقص.
 * - الكتابة المباشرة مسموحة (yyyy-mm-dd) والأسهم تتنقل بين الأيام، ولا تصل للنموذج قيمة ناقصة.
 * الواجهة مطابقة لـ input: تستقبل value وتُطلق onChange بحدث حقيقي فيه e.target.value.
 */

type InputProps = InputHTMLAttributes<HTMLInputElement>;

const isoRe = /^\d{4}-\d{2}-\d{2}$/;
const validIso = (v: string) => isoRe.test(v) && toIso(fromIso(v)) === v;
const addDays = (d: Date, n: number) => new Date(d.getFullYear(), d.getMonth(), d.getDate() + n);
const weekDays = ["س", "ح", "ن", "ث", "ر", "خ", "ج"]; // السبت ← الجمعة

/** يكتب قيمة في الحقل كأن المستخدم كتبها، فيُطلق React حدث onChange حقيقياً. */
function setNativeValue(input: HTMLInputElement, value: string) {
  Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, "value")!.set!.call(input, value);
  input.dispatchEvent(new Event("input", { bubbles: true }));
}

/** يضع النافذة المنبثقة تحت الحقل (أو فوقه إن لم تتسع الشاشة)، محاذاةً لبدايته في الاتجاه العربي. */
function placePopover(anchor: HTMLElement, pop: HTMLElement) {
  const r = anchor.getBoundingClientRect();
  const w = pop.offsetWidth || 300;
  const h = pop.offsetHeight || 340;
  const below = r.bottom + 6 + h <= window.innerHeight;
  pop.style.top = `${below ? r.bottom + 6 : Math.max(8, r.top - h - 6)}px`;
  pop.style.left = `${Math.min(Math.max(8, r.right - w), window.innerWidth - w - 8)}px`;
}

function usePopover() {
  const id = useId().replace(/:/g, "");
  const anchor = useRef<HTMLDivElement>(null);
  const pop = useRef<HTMLDivElement>(null);
  const [open, setOpen] = useState(false);

  useEffect(() => {
    const el = pop.current;
    if (!el) return;
    const onBefore = (e: Event) => {
      const next = (e as ToggleEvent).newState === "open";
      if (next && anchor.current) requestAnimationFrame(() => anchor.current && placePopover(anchor.current, el));
      setOpen(next);
    };
    const reposition = () => el.matches(":popover-open") && anchor.current && placePopover(anchor.current, el);
    el.addEventListener("beforetoggle", onBefore);
    window.addEventListener("resize", reposition);
    window.addEventListener("scroll", reposition, true);
    return () => {
      el.removeEventListener("beforetoggle", onBefore);
      window.removeEventListener("resize", reposition);
      window.removeEventListener("scroll", reposition, true);
    };
  }, []);

  const show = () => { const el = pop.current; if (el && !el.matches(":popover-open")) el.showPopover(); };
  const hide = () => { const el = pop.current; if (el?.matches(":popover-open")) el.hidePopover(); };
  return { id, anchor, pop, open, show, hide };
}

const popClass = "fixed inset-auto m-0 rounded-xl border-0 bg-surface p-3 text-fg shadow-pop ring-1 ring-line [&:popover-open]:animate-scale-in";

export function DateInput({ type: _type, value, onChange, min, max, disabled, className = "", placeholder = "yyyy-mm-dd", required, ...rest }: InputProps) {
  const input = useRef<HTMLInputElement>(null);
  const { id, anchor, pop, open, show, hide } = usePopover();
  const current = typeof value === "string" ? value : "";
  const [text, setText] = useState(current);
  const [cursor, setCursor] = useState(() => (validIso(current) ? fromIso(current) : new Date()));
  const [mode, setMode] = useState<"days" | "months">("days");

  // مزامنة القيمة القادمة من الخارج (تغيير الفلتر، إعادة ضبط النموذج...)
  useEffect(() => {
    setText(current);
    if (validIso(current)) setCursor(fromIso(current));
  }, [current]);

  const minD = typeof min === "string" && validIso(min) ? min : undefined;
  const maxD = typeof max === "string" && validIso(max) ? max : undefined;
  const allowed = (iso: string) => (!minD || iso >= minD) && (!maxD || iso <= maxD);
  const today = toIso(new Date());

  const pick = (iso: string) => {
    if (!allowed(iso) || !input.current) return;
    setNativeValue(input.current, iso);
    hide();
  };

  const days = useMemo(() => {
    const first = new Date(cursor.getFullYear(), cursor.getMonth(), 1);
    const start = addDays(first, -((first.getDay() + 1) % 7)); // بداية الأسبوع السبت
    return Array.from({ length: 42 }, (_, i) => addDays(start, i));
  }, [cursor]);

  const onKeyDown = (e: KeyboardEvent<HTMLInputElement>) => {
    if ((e.altKey && e.key === "ArrowDown") || e.key === "F4") { e.preventDefault(); show(); return; }
    if (!open) return;
    // في الواجهة العربية السهم الأيسر يعني «التالي»
    const step: Record<string, number> = { ArrowLeft: 1, ArrowRight: -1, ArrowDown: 7, ArrowUp: -7, PageDown: 30, PageUp: -30 };
    if (e.key in step) { e.preventDefault(); setMode("days"); setCursor((c) => addDays(c, step[e.key]!)); }
    else if (e.key === "Enter") { e.preventDefault(); pick(toIso(cursor)); }
  };

  return (
    <div ref={anchor} className="relative">
      <input
        {...rest}
        ref={input}
        dir="ltr"
        lang="en"
        inputMode="numeric"
        autoComplete="off"
        disabled={disabled}
        required={required}
        placeholder={placeholder}
        value={text}
        onFocus={(e) => { rest.onFocus?.(e); show(); }}
        onKeyDown={onKeyDown}
        onChange={(e) => {
          const v = toLatinDigits(e.target.value).replace(/[^\d-]/g, "").slice(0, 10);
          setText(v);
          // لا نمرر للنموذج إلا تاريخاً كاملاً صحيحاً أو حقلاً فارغاً
          if (v === "" || (validIso(v) && allowed(v))) {
            if (v) setCursor(fromIso(v));
            e.target.value = v;
            onChange?.(e);
          }
        }}
        onBlur={(e) => { rest.onBlur?.(e); if (text !== current) setText(current); }}
        className={`w-full rounded-lg border border-line bg-surface py-2 pe-3 ps-9 text-start font-mono text-sm tabular-nums text-fg outline-none transition placeholder:font-sans placeholder:text-faint focus:border-primary focus:ring-3 focus:ring-primary/15 disabled:bg-surface-alt disabled:text-muted ${className}`}
      />
      <button type="button" tabIndex={-1} disabled={disabled} popoverTarget={id} aria-label="فتح التقويم"
        className="absolute inset-y-0 start-0 grid w-9 place-items-center text-faint hover:text-primary disabled:opacity-50">
        <CalendarDays className="size-4" />
      </button>

      <div ref={pop} id={id} popover="auto" dir="rtl" className={`${popClass} w-[19rem]`} onMouseDown={(e) => e.preventDefault()}>
        <div className="mb-2 flex items-center justify-between">
          <button type="button" className="rounded-lg p-1.5 text-muted hover:bg-surface-alt hover:text-fg" aria-label="السابق"
            onClick={() => setCursor((c) => (mode === "days" ? new Date(c.getFullYear(), c.getMonth() - 1, 1) : new Date(c.getFullYear() - 1, c.getMonth(), 1)))}>
            <ChevronRight className="size-4" />
          </button>
          <button type="button" onClick={() => setMode((m) => (m === "days" ? "months" : "days"))} className="rounded-lg px-3 py-1 text-sm font-bold hover:bg-surface-alt">
            {mode === "days" ? fmtMonth(cursor) : cursor.getFullYear()}
          </button>
          <button type="button" className="rounded-lg p-1.5 text-muted hover:bg-surface-alt hover:text-fg" aria-label="التالي"
            onClick={() => setCursor((c) => (mode === "days" ? new Date(c.getFullYear(), c.getMonth() + 1, 1) : new Date(c.getFullYear() + 1, c.getMonth(), 1)))}>
            <ChevronLeft className="size-4" />
          </button>
        </div>

        {mode === "days" ? (
          <div role="grid" className="grid grid-cols-7 gap-0.5 text-center">
            {weekDays.map((d, i) => <span key={d} className={`py-1 text-[11px] font-semibold ${i === 6 ? "text-danger/70" : "text-faint"}`}>{d}</span>)}
            {days.map((d) => {
              const iso = toIso(d);
              const inMonth = d.getMonth() === cursor.getMonth();
              const selected = iso === current;
              const focused = iso === toIso(cursor);
              const off = !allowed(iso);
              return (
                <button key={iso} type="button" role="gridcell" aria-selected={selected} disabled={off} onClick={() => pick(iso)}
                  className={`relative grid h-9 place-items-center rounded-lg font-mono text-sm tabular-nums transition
                    ${selected ? "bg-primary font-bold text-white shadow-sm" : focused ? "bg-primary-soft text-primary" : "hover:bg-surface-alt"}
                    ${!inMonth && !selected ? "text-faint/60" : ""} ${d.getDay() === 5 && !selected ? "text-danger/80" : ""}
                    ${off ? "cursor-not-allowed opacity-30 hover:bg-transparent" : ""}`}>
                  {d.getDate()}
                  {iso === today && !selected && <i className="absolute bottom-1 size-1 rounded-full bg-primary" />}
                </button>
              );
            })}
          </div>
        ) : (
          <div className="grid grid-cols-3 gap-1.5">
            {Array.from({ length: 12 }, (_, m) => (
              <button key={m} type="button" onClick={() => { setCursor(new Date(cursor.getFullYear(), m, 1)); setMode("days"); }}
                className={`rounded-lg py-2.5 text-sm ${m === cursor.getMonth() ? "bg-primary font-bold text-white" : "hover:bg-surface-alt"}`}>
                {new Date(2000, m, 1).toLocaleDateString(LOCALE, { month: "long" })}
              </button>
            ))}
          </div>
        )}

        <div className="mt-2 flex items-center justify-between border-t border-line pt-2 text-xs">
          <button type="button" disabled={!allowed(today)} onClick={() => pick(today)} className="rounded-md px-2 py-1 font-semibold text-primary hover:bg-primary-soft disabled:opacity-40">اليوم</button>
          <span className="whitespace-nowrap font-mono text-faint tabular-nums" dir="ltr">{toIso(cursor)}</span>
          {!required && current
            ? <button type="button" onClick={() => { if (input.current) setNativeValue(input.current, ""); hide(); }} className="rounded-md px-2 py-1 text-muted hover:bg-surface-alt">مسح</button>
            : <span className="w-8" />}
        </div>
      </div>
    </div>
  );
}

/** حقل وقت 24 ساعة (HH:mm) بقائمة مقترحة كل ربع ساعة، وبأرقام لاتينية. */
export function TimeInput({ type: _type, value, onChange, disabled, className = "", min = "06:00", max = "22:00", ...rest }: InputProps) {
  const input = useRef<HTMLInputElement>(null);
  const list = useRef<HTMLDivElement>(null);
  const { id, anchor, pop, open, show, hide } = usePopover();
  const current = typeof value === "string" ? value : "";
  const [text, setText] = useState(current);
  useEffect(() => setText(current), [current]);

  const slots = useMemo(() => {
    const out: string[] = [];
    for (let m = 0; m < 24 * 60; m += 15) {
      const t = `${String(Math.floor(m / 60)).padStart(2, "0")}:${String(m % 60).padStart(2, "0")}`;
      if (t >= String(min) && t <= String(max)) out.push(t);
    }
    return out;
  }, [min, max]);

  // عند الفتح: تمرير القائمة إلى الوقت الحالي
  useEffect(() => {
    if (open) list.current?.querySelector<HTMLElement>("[aria-selected=true]")?.scrollIntoView({ block: "center" });
  }, [open]);

  const commit = (t: string) => {
    if (input.current) setNativeValue(input.current, t);
    hide();
  };

  return (
    <div ref={anchor} className="relative">
      <input
        {...rest}
        ref={input}
        dir="ltr"
        lang="en"
        inputMode="numeric"
        autoComplete="off"
        placeholder="--:--"
        disabled={disabled}
        value={text}
        onFocus={(e) => { rest.onFocus?.(e); show(); }}
        onChange={(e) => {
          let v = toLatinDigits(e.target.value).replace(/[^\d:]/g, "");
          if (/^\d{3,4}$/.test(v)) v = `${v.slice(0, 2)}:${v.slice(2)}`;
          v = v.slice(0, 5);
          setText(v);
          const ok = /^([01]\d|2[0-3]):[0-5]\d$/.test(v);
          if (v === "" || ok) { e.target.value = v; onChange?.(e); }
        }}
        onBlur={(e) => { rest.onBlur?.(e); if (text !== current) setText(current); }}
        className={`w-full rounded-lg border border-line bg-surface py-1.5 pe-2 ps-8 font-mono text-sm tabular-nums outline-none focus:border-primary focus:ring-2 focus:ring-primary/15 ${className}`}
      />
      <button type="button" tabIndex={-1} popoverTarget={id} aria-label="اختيار الوقت" className="absolute inset-y-0 start-0 grid w-8 place-items-center text-faint hover:text-primary">
        <Clock className="size-3.5" />
      </button>
      <div ref={pop} id={id} popover="auto" className={`${popClass} w-28 !p-1`} onMouseDown={(e) => e.preventDefault()}>
        <div ref={list} className="max-h-56 overflow-auto" role="listbox">
          {slots.map((t) => (
            <button key={t} type="button" role="option" aria-selected={t === current} onClick={() => commit(t)}
              className={`block w-full rounded-md px-2 py-1.5 text-center font-mono text-sm tabular-nums ${t === current ? "bg-primary font-bold text-white" : "hover:bg-surface-alt"}`}>
              {t}
            </button>
          ))}
        </div>
      </div>
    </div>
  );
}
