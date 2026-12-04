import { useEffect, useRef, type ReactNode } from "react";
import { X } from "lucide-react";

/**
 * فتح وإغلاق <dialog> مع نقل التركيز لأول حقل إدخال (أو للوحة نفسها إن لم توجد حقول)
 * بدل زر الإغلاق الذي يختاره المتصفح افتراضياً.
 */
function useDialog(ref: React.RefObject<HTMLDialogElement | null>, open: boolean) {
  useEffect(() => {
    const dialog = ref.current;
    if (!dialog) return;
    if (open && !dialog.open) {
      dialog.showModal();
      const field = dialog.querySelector<HTMLElement>("[data-dialog-body] :is([data-autofocus],input:is([type=text],[type=search],[type=number],:not([type])),textarea)");
      (field ?? dialog.querySelector<HTMLElement>("[data-dialog-panel]"))?.focus();
    }
    if (!open && dialog.open) dialog.close();
  }, [ref, open]);
}

// تنبيه: React يوصل حدث close لنافذة متداخلة إلى onClose كل <dialog> أعلى منها في الشجرة، فإغلاق نافذة فُتحت من لوحة
// جانبية كان يغلق اللوحة معها. لذا لا يُغلق كل عنصر إلا بحدثه هو (e.target هو العنصر نفسه)، كما في النقر خارج اللوحة.

/**
 * نافذة حوار (Modal) مبنية على عنصر <dialog> الأصلي في المتصفح: يحبس التركيز داخلها، يغلق بـ Esc،
 * ويُعلن لقارئات الشاشة كحوار، دون مكتبة خارجية.
 */
export function Modal({
  open, onClose, title, children, footer, size = "md",
}: { open: boolean; onClose: () => void; title: string; children: ReactNode; footer?: ReactNode; size?: "md" | "lg" }) {
  const ref = useRef<HTMLDialogElement>(null);

  useDialog(ref, open);

  return (
    <dialog
      ref={ref}
      onClose={(e) => e.target === ref.current && onClose()}
      onClick={(e) => e.target === ref.current && onClose()}
      className={`m-auto w-[calc(100%-2rem)] ${size === "lg" ? "max-w-3xl" : "max-w-lg"} rounded-xl bg-surface p-0 text-fg shadow-pop ring-1 ring-line backdrop:bg-[rgb(15_30_48/0.45)]`}
    >
      {open && (
        <div data-dialog-panel tabIndex={-1} className="animate-scale-in flex max-h-[85vh] flex-col outline-none">
          <header className="flex items-center justify-between border-b border-line px-5 py-3.5">
            <h2 className="text-base font-bold">{title}</h2>
            <button onClick={onClose} aria-label="إغلاق" className="rounded-lg p-1.5 text-muted hover:bg-surface-alt hover:text-fg">
              <X className="size-4" />
            </button>
          </header>
          <div data-dialog-body className="min-h-0 flex-1 overflow-auto px-5 py-4">{children}</div>
          {footer && <footer className="flex flex-wrap justify-end gap-2 border-t border-line bg-surface-alt/50 px-5 py-3">{footer}</footer>}
        </div>
      )}
    </dialog>
  );
}

/** لوحة جانبية (Drawer) لعرض التفاصيل دون مغادرة القائمة. تظهر على الجانب الأيسر في الواجهة العربية. */
export function Drawer({
  open, onClose, title, subtitle, children, footer, size = "md",
}: { open: boolean; onClose: () => void; title: string; subtitle?: ReactNode; children: ReactNode; footer?: ReactNode; size?: "md" | "lg" }) {
  const ref = useRef<HTMLDialogElement>(null);

  useDialog(ref, open);

  return (
    <dialog
      ref={ref}
      onClose={(e) => e.target === ref.current && onClose()}
      onClick={(e) => e.target === ref.current && onClose()}
      className={`m-0 ms-auto h-full max-h-none w-full ${size === "lg" ? "max-w-3xl" : "max-w-xl"} bg-transparent p-0 backdrop:bg-slate-950/40`}
    >
      {open && (
        <div data-dialog-panel tabIndex={-1} className="animate-slide-from-end flex h-full flex-col bg-surface text-fg shadow-pop outline-none">
          <header className="flex items-start justify-between gap-3 border-b border-line px-5 py-4">
            <div className="min-w-0">
              <h2 className="truncate text-lg font-bold">{title}</h2>
              {subtitle && <div className="mt-1 text-sm text-muted">{subtitle}</div>}
            </div>
            <button onClick={onClose} aria-label="إغلاق" className="rounded-lg p-1.5 text-muted hover:bg-surface-alt hover:text-fg">
              <X className="size-5" />
            </button>
          </header>
          <div data-dialog-body className="min-h-0 flex-1 overflow-auto px-5 py-4">{children}</div>
          {footer && <footer className="flex flex-wrap justify-end gap-2 border-t border-line bg-surface-alt/50 px-5 py-3">{footer}</footer>}
        </div>
      )}
    </dialog>
  );
}

/** تبويبات داخل الصفحة مع عدّاد اختياري لكل تبويب. */
export function Tabs<K extends string>({
  tabs, active, onChange,
}: { tabs: { key: K; label: string; count?: number; icon?: ReactNode }[]; active: K; onChange: (key: K) => void }) {
  return (
    // على الشاشات الضيقة يُمرَّر الشريط أفقياً بدل أن يوسّع الصفحة؛ الخط السفلي ظل داخلي فلا يقصّه التمرير
    <div role="tablist" className="scrollbar-none flex gap-1 overflow-x-auto shadow-[inset_0_-1px_0_var(--sr-line)]">
      {tabs.map((t) => {
        const selected = t.key === active;
        return (
          <button
            key={t.key}
            role="tab"
            aria-selected={selected}
            onClick={() => onChange(t.key)}
            className={`flex shrink-0 items-center gap-2 whitespace-nowrap border-b-2 px-4 py-2.5 text-sm transition ${
              selected ? "border-primary font-bold text-primary" : "border-transparent text-muted hover:text-fg"
            }`}
          >
            {t.icon}
            {t.label}
            {t.count !== undefined && (
              <span key={t.count} className={`animate-pop rounded-full px-2 py-0.5 text-xs tabular-nums ${selected ? "bg-primary text-primary-fg" : "bg-surface-alt text-muted"}`}>
                {t.count}
              </span>
            )}
          </button>
        );
      })}
    </div>
  );
}
