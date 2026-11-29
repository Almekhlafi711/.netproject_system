import type { ReactNode } from "react";
import { ChevronFirst, ChevronLast, ChevronLeft, ChevronRight, Plus, Printer, Save, Search, Trash2 } from "lucide-react";
import { Shortcuts, useShortcut } from "../../workspace/shortcuts";

/**
 * شريط الأدوات الموحد لكل شاشات المستندات (أسلوب أونكس): جديد، حفظ، بحث، طباعة، والتنقل بين السجلات.
 * كل زر يظهر فقط إن مُرِّر له معالج، ويعمل أيضاً باختصاره من لوحة المفاتيح.
 */
export interface ToolbarProps {
  onNew?: () => void;
  onSave?: () => void;
  onSearch?: () => void;
  onPrint?: () => void;
  onDelete?: () => void;
  onNavigate?: (to: "first" | "prev" | "next" | "last") => void;
  canSave?: boolean;
  isSaving?: boolean;
  /** أزرار إضافية خاصة بالشاشة (ترحيل، اعتماد، تصدير...). */
  extra?: ReactNode;
}

export function Toolbar({ onNew, onSave, onSearch, onPrint, onDelete, onNavigate, canSave = true, isSaving, extra }: ToolbarProps) {
  useShortcut(Shortcuts.new, () => onNew?.(), { enabled: !!onNew });
  useShortcut(Shortcuts.save, () => canSave && onSave?.(), { enabled: !!onSave });
  useShortcut(Shortcuts.search, () => onSearch?.(), { enabled: !!onSearch });
  useShortcut(Shortcuts.print, () => onPrint?.(), { enabled: !!onPrint });
  useShortcut(Shortcuts.first, () => onNavigate?.("first"), { enabled: !!onNavigate });
  useShortcut(Shortcuts.last, () => onNavigate?.("last"), { enabled: !!onNavigate });
  useShortcut(Shortcuts.prev, () => onNavigate?.("prev"), { enabled: !!onNavigate });
  useShortcut(Shortcuts.next, () => onNavigate?.("next"), { enabled: !!onNavigate });

  return (
    <div role="toolbar" aria-label="أدوات الشاشة" className="flex flex-wrap items-center gap-1 rounded-xl bg-surface p-1.5 shadow-card ring-1 ring-line">
      {onNew && <ToolButton label="جديد" hint="F2" icon={<Plus className="size-4" />} onClick={onNew} />}
      {onSave && <ToolButton label={isSaving ? "جارٍ الحفظ…" : "حفظ"} hint="Ctrl+S" icon={<Save className="size-4" />} onClick={onSave} disabled={!canSave || isSaving} primary />}
      {onSearch && <ToolButton label="بحث" hint="F3" icon={<Search className="size-4" />} onClick={onSearch} />}
      {onPrint && <ToolButton label="طباعة" hint="Ctrl+P" icon={<Printer className="size-4" />} onClick={onPrint} />}
      {onDelete && <ToolButton label="إلغاء/حذف" icon={<Trash2 className="size-4" />} onClick={onDelete} danger />}
      {extra}
      {onNavigate && (
        <div className="ms-auto flex items-center gap-0.5" role="group" aria-label="التنقل بين السجلات">
          <ToolButton label="" aria="الأول" hint="Ctrl+Home" icon={<ChevronLast className="size-4" />} onClick={() => onNavigate("first")} />
          <ToolButton label="" aria="السابق" hint="Alt+→" icon={<ChevronRight className="size-4" />} onClick={() => onNavigate("prev")} />
          <ToolButton label="" aria="التالي" hint="Alt+←" icon={<ChevronLeft className="size-4" />} onClick={() => onNavigate("next")} />
          <ToolButton label="" aria="الأخير" hint="Ctrl+End" icon={<ChevronFirst className="size-4" />} onClick={() => onNavigate("last")} />
        </div>
      )}
    </div>
  );
}

export function ToolButton({
  label, hint, onClick, disabled, primary, danger, aria, icon,
}: {
  label: string;
  hint?: string;
  onClick: () => void;
  disabled?: boolean;
  primary?: boolean;
  danger?: boolean;
  aria?: string;
  icon?: ReactNode;
}) {
  const tone = primary
    ? "bg-primary text-primary-fg hover:bg-primary-hover"
    : danger
      ? "text-danger hover:bg-danger-soft"
      : "text-fg hover:bg-surface-alt";
  const name = aria ?? label;
  return (
    <button
      type="button"
      onClick={onClick}
      disabled={disabled}
      aria-label={name}
      title={hint ? `${name} (${hint})` : name}
      className={`inline-flex h-8 items-center gap-1.5 rounded-lg px-2.5 text-sm font-medium transition disabled:opacity-50 ${tone}`}
    >
      {icon}
      {label}
    </button>
  );
}
