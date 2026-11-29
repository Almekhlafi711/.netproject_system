import type { ReactNode } from "react";
import { ChevronLeft, Home } from "lucide-react";
import { Button } from "./button";

/**
 * ترويسة الصفحة الموحدة بترتيب ثابت: مسار التنقل، ثم العنوان ووصف يحمل العدد (مثل «9 عميل ضمن نطاقك»)،
 * وفي الجهة المقابلة أزرار الإجراءات وزر رجوع اختياري. تُعرض على خلفية الصفحة مباشرة (لا داخل بطاقة)
 * فتبقى الحاويات للمحتوى. كل الشاشات تستخدمها فتتشابه ويسهل تعلمها.
 */
export function PageHeader({
  title, subtitle, breadcrumb = [], onBack, backLabel = "رجوع", actions, icon,
}: {
  title: string;
  subtitle?: ReactNode;
  breadcrumb?: string[];
  onBack?: () => void;
  backLabel?: string;
  actions?: ReactNode;
  icon?: ReactNode;
}) {
  return (
    <header className="mb-1 space-y-2.5">
      {breadcrumb.length > 0 && (
        <nav aria-label="مسار التنقل" className="flex items-center gap-1.5 overflow-x-auto text-[13px] text-faint">
          <Home className="size-3.5 shrink-0" aria-hidden />
          {breadcrumb.map((part, i) => (
            <span key={`${part}-${i}`} className="flex items-center gap-1.5">
              <ChevronLeft className="size-3 text-faint" aria-hidden />
              <span className={`whitespace-nowrap ${i === breadcrumb.length - 1 ? "font-medium text-fg" : "text-muted"}`}>{part}</span>
            </span>
          ))}
        </nav>
      )}
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div className="min-w-0">
          <h1 className="flex items-center gap-2.5 text-xl font-bold leading-tight text-fg sm:text-[1.625rem]">
            {icon && <span className="hidden text-primary sm:inline-flex [&>svg]:size-6" aria-hidden>{icon}</span>}
            {title}
          </h1>
          {subtitle && <p className="mt-1 text-sm text-muted">{subtitle}</p>}
        </div>
        <div className="flex flex-wrap items-center gap-2">
          {actions}
          {onBack && (
            <Button variant="secondary" onClick={onBack} icon={<span aria-hidden>→</span>}>
              {backLabel}
            </Button>
          )}
        </div>
      </div>
    </header>
  );
}

/** بطاقة الفلاتر فوق الجدول بتخطيط شبكي متجاوب. */
export function FilterCard({ children }: { children: ReactNode }) {
  return (
    <div className="grid grid-cols-1 gap-3 rounded-xl bg-surface p-4 shadow-card ring-1 ring-line sm:grid-cols-2 lg:grid-cols-3">
      {children}
    </div>
  );
}

/** شارة حالة بنقطة ملونة (نشط ● / غير نشط ●). */
export function StatusPill({ active, activeText = "نشط", inactiveText = "غير نشط" }: { active: boolean; activeText?: string; inactiveText?: string }) {
  return (
    <span
      className={`inline-flex items-center gap-1.5 rounded-full px-2.5 py-0.5 text-xs font-semibold ${
        active ? "bg-success-soft text-success" : "bg-surface-alt text-muted"
      }`}
    >
      <span className={`size-1.5 rounded-full ${active ? "bg-success" : "bg-faint"}`} />
      {active ? activeText : inactiveText}
    </span>
  );
}
