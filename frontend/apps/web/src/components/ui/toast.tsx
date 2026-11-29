import { useEffect, useState } from "react";
import { CheckCircle2, Info, MessageCircle, TriangleAlert, X, XCircle } from "lucide-react";

/**
 * إشعارات منبثقة (Toast) خفيفة: تأكيد الحفظ أو سبب الرفض، تختفي تلقائياً.
 * مخزن بسيط خارج React حتى يمكن استدعاؤها من أي مكان: toast.success("تم الحفظ").
 * يمكن أن يحمل الإشعار زر إجراء (مثل «فتح المحادثة») ويُظهر شريط مدة متناقص.
 */
type Kind = "success" | "error" | "info" | "warning" | "message";
interface ToastAction { label: string; run: () => void }
interface ToastItem { id: number; kind: Kind; title: string; detail?: string; action?: ToastAction; duration: number }

let nextId = 1;
let items: ToastItem[] = [];
const listeners = new Set<(items: ToastItem[]) => void>();

function push(kind: Kind, title: string, detail?: string, action?: ToastAction) {
  const duration = kind === "error" ? 7000 : kind === "message" ? 6500 : 4000;
  const item = { id: nextId++, kind, title, detail, action, duration };
  items = [...items, item].slice(-4);
  listeners.forEach((l) => l(items));
  setTimeout(() => dismiss(item.id), duration);
}

function dismiss(id: number) {
  items = items.filter((t) => t.id !== id);
  listeners.forEach((l) => l(items));
}

export const toast = {
  success: (title: string, detail?: string) => push("success", title, detail),
  error: (title: string, detail?: string) => push("error", title, detail),
  info: (title: string, detail?: string, action?: ToastAction) => push("info", title, detail, action),
  warning: (title: string, detail?: string) => push("warning", title, detail),
  /** رسالة واردة: أيقونة المحادثة وزر لفتحها. */
  message: (title: string, detail: string, action: ToastAction) => push("message", title, detail, action),
};

const styles: Record<Kind, { icon: typeof Info; tone: string; bar: string }> = {
  success: { icon: CheckCircle2, tone: "text-success", bar: "bg-success" },
  error: { icon: XCircle, tone: "text-danger", bar: "bg-danger" },
  info: { icon: Info, tone: "text-info", bar: "bg-info" },
  warning: { icon: TriangleAlert, tone: "text-warning", bar: "bg-warning" },
  message: { icon: MessageCircle, tone: "text-primary", bar: "bg-primary" },
};

export function ToastViewport() {
  const [list, setList] = useState<ToastItem[]>(items);
  useEffect(() => {
    listeners.add(setList);
    return () => void listeners.delete(setList);
  }, []);

  return (
    <div aria-live="polite" className="pointer-events-none fixed bottom-4 start-4 z-[100] flex w-[22rem] max-w-[calc(100vw-2rem)] flex-col gap-2">
      {list.map((t) => {
        const { icon: Icon, tone, bar } = styles[t.kind];
        return (
          <div key={t.id} role={t.kind === "error" ? "alert" : "status"}
            className="animate-scale-in pointer-events-auto relative overflow-hidden rounded-xl bg-surface shadow-pop ring-1 ring-line">
            <div className="flex gap-3 p-3.5">
              <span className={`grid size-8 shrink-0 place-items-center rounded-full ${tone}`} style={{ background: "color-mix(in srgb, currentColor 12%, transparent)" }}>
                <Icon className="size-4" aria-hidden />
              </span>
              <div className="min-w-0 flex-1">
                <p className="text-sm font-semibold text-fg">{t.title}</p>
                {t.detail && <p className="mt-0.5 line-clamp-2 text-xs text-muted">{t.detail}</p>}
                {t.action && (
                  <button
                    onClick={() => {
                      t.action!.run();
                      dismiss(t.id);
                    }}
                    className="mt-2 rounded-lg bg-primary-soft px-2.5 py-1 text-xs font-bold text-primary hover:bg-primary hover:text-primary-fg"
                  >
                    {t.action.label}
                  </button>
                )}
              </div>
              <button onClick={() => dismiss(t.id)} aria-label="إغلاق" className="self-start rounded p-0.5 text-faint hover:text-fg"><X className="size-4" /></button>
            </div>
            {/* شريط المدة المتبقية قبل الاختفاء */}
            <span className={`toast-timer absolute bottom-0 start-0 h-0.5 ${bar}`} style={{ animationDuration: `${t.duration}ms` }} />
          </div>
        );
      })}
    </div>
  );
}
