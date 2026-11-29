import { Home, X } from "lucide-react";
import { useWorkspace } from "../workspace/workspace";

/**
 * شريط التبويبات: تبويب لكل شاشة مفتوحة (العمل على عدة شاشات معاً كأونكس).
 * لا يظهر ما دامت الشاشة الوحيدة المفتوحة هي الرئيسية، فلا يأخذ مساحة بلا فائدة.
 * إغلاق بزر ✕ أو بالزر الأوسط للفأرة أو Alt+W.
 */
export function TabBar() {
  const { tabs, activeKey, activate, close, closeOthers, closeAll } = useWorkspace();
  if (tabs.length < 2) return null;

  return (
    <div role="tablist" aria-label="الشاشات المفتوحة" className="scrollbar-none flex h-10 shrink-0 items-end gap-0.5 overflow-x-auto border-b border-line bg-surface px-2">
      {tabs.map((tab) => {
        const active = tab.key === activeKey;
        const isHome = tab.screen === "home";
        return (
          <div
            key={tab.key}
            role="tab"
            aria-selected={active}
            tabIndex={active ? 0 : -1}
            onClick={() => activate(tab.key)}
            onAuxClick={(e) => e.button === 1 && !isHome && close(tab.key)}
            onKeyDown={(e) => (e.key === "Enter" || e.key === " ") && activate(tab.key)}
            className={`group relative flex h-9 max-w-52 shrink-0 cursor-pointer items-center gap-1.5 border-b-2 px-3 text-[13px] transition ${
              active ? "border-primary font-semibold text-primary" : "border-transparent text-muted hover:text-fg"
            }`}
          >
            {isHome && <Home className="size-3.5" aria-hidden />}
            <span className="truncate">{tab.title}</span>
            {!isHome && (
              <button
                aria-label={`إغلاق ${tab.title}`}
                onClick={(e) => {
                  e.stopPropagation();
                  close(tab.key);
                }}
                className={`rounded p-0.5 text-faint hover:bg-surface-alt hover:text-fg ${active ? "" : "opacity-0 group-hover:opacity-100"} focus:opacity-100`}
              >
                <X className="size-3" />
              </button>
            )}
          </div>
        );
      })}
      {tabs.length > 2 && activeKey && (
        <div className="ms-auto flex shrink-0 gap-1 self-center ps-2 text-xs text-muted">
          <button onClick={() => closeOthers(activeKey)} className="rounded px-2 py-1 hover:bg-surface-alt hover:text-fg">إغلاق الباقي</button>
          <button onClick={closeAll} className="rounded px-2 py-1 hover:bg-surface-alt hover:text-fg">إغلاق الكل</button>
        </div>
      )}
    </div>
  );
}
