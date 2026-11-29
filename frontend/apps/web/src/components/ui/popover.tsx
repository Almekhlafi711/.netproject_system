import { useEffect, useRef, useState, type ReactNode } from "react";
import { SlidersHorizontal } from "lucide-react";

/** قائمة منبثقة تُغلق بالنقر خارجها أو بـ Esc. */
export function useDismiss<E extends HTMLElement>(open: boolean, close: () => void) {
  const ref = useRef<E>(null);
  useEffect(() => {
    if (!open) return;
    const onPointer = (e: Event) => !ref.current?.contains(e.target as Node) && close();
    const onKey = (e: KeyboardEvent) => e.key === "Escape" && close();
    document.addEventListener("mousedown", onPointer);
    document.addEventListener("keydown", onKey);
    return () => {
      document.removeEventListener("mousedown", onPointer);
      document.removeEventListener("keydown", onKey);
    };
  }, [open, close]);
  return ref;
}

/**
 * زر «فلاتر» بعدد الفلاتر الفعّالة، يفتح لوحة الفلاتر الثانوية (الحالة، طريقة الدفع، الفترة...). الفلاتر الأكثر استخداماً
 * تبقى ظاهرة في شريط الجدول، والبقية هنا: الشريط هادئ والقدرة كاملة.
 */
export function FilterMenu({ active, onClear, children }: { active: number; onClear: () => void; children: ReactNode }) {
  const [open, setOpen] = useState(false);
  const ref = useDismiss<HTMLDivElement>(open, () => setOpen(false));
  return (
    <div className="relative" ref={ref}>
      <button type="button" onClick={() => setOpen((v) => !v)} aria-expanded={open}
        className={`inline-flex h-[34px] items-center gap-1.5 rounded-lg px-3 text-sm font-medium ring-1 transition ${
          active ? "bg-primary-soft text-primary ring-primary/30" : "text-muted ring-line-strong hover:text-fg"
        }`}>
        <SlidersHorizontal className="size-3.5" /> فلاتر
        {active > 0 && <span className="rounded-full bg-primary px-1.5 text-[11px] tabular-nums text-primary-fg">{active}</span>}
      </button>
      {open && (
        <div className="animate-scale-in absolute start-0 z-30 mt-1.5 w-[min(20rem,calc(100vw-2rem))] space-y-3 rounded-xl bg-surface p-4 shadow-pop ring-1 ring-line">
          {children}
          {active > 0 && (
            <button type="button" onClick={onClear} className="w-full rounded-lg py-1.5 text-sm font-medium text-danger hover:bg-danger-soft">
              مسح الفلاتر
            </button>
          )}
        </div>
      )}
    </div>
  );
}
