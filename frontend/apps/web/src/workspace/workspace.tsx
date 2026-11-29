import { createContext, useCallback, useContext, useMemo, useState, type ReactNode } from "react";

/**
 * مساحة العمل بتبويبات (مثل أونكس): كل شاشة تُفتح في تبويب مستقل.
 * التبويبات المفتوحة تبقى مركّبة (مخفية) فتحتفظ كل شاشة بحالتها: فلترها، بحثها، نموذجها غير المحفوظ.
 * فتح شاشة مفتوحة أصلاً ينقل المستخدم إلى تبويبها بدل تكرارها.
 */
export interface Tab {
  /** معرّف فريد: للشاشات المتعددة النسخ (مثل «فاتورة 123») يُضاف إليه معرّف السجل. */
  key: string;
  screen: string;
  title: string;
  params?: Record<string, string>;
}

interface WorkspaceState {
  tabs: Tab[];
  activeKey: string | null;
  open: (tab: Tab) => void;
  close: (key: string) => void;
  activate: (key: string) => void;
  closeOthers: (key: string) => void;
  closeAll: () => void;
  nextTab: (direction: 1 | -1) => void;
}

const WorkspaceContext = createContext<WorkspaceState | null>(null);

export function WorkspaceProvider({ children, home }: { children: ReactNode; home: Tab }) {
  const [tabs, setTabs] = useState<Tab[]>([home]);
  const [activeKey, setActiveKey] = useState<string | null>(home.key);

  const open = useCallback((tab: Tab) => {
    setTabs((current) => (current.some((t) => t.key === tab.key) ? current : [...current, tab]));
    setActiveKey(tab.key);
  }, []);

  const close = useCallback(
    (key: string) => {
      setTabs((current) => {
        const index = current.findIndex((t) => t.key === key);
        const next = current.filter((t) => t.key !== key);
        // عند إغلاق التبويب النشط ننتقل إلى جاره
        setActiveKey((active) => (active !== key ? active : (next[Math.min(index, next.length - 1)]?.key ?? null)));
        return next;
      });
    },
    [],
  );

  const closeOthers = useCallback((key: string) => {
    setTabs((current) => current.filter((t) => t.key === key || t.key === home.key));
    setActiveKey(key);
  }, [home.key]);

  const closeAll = useCallback(() => {
    setTabs([home]);
    setActiveKey(home.key);
  }, [home]);

  const nextTab = useCallback(
    (direction: 1 | -1) => {
      if (tabs.length < 2) return;
      const index = tabs.findIndex((t) => t.key === activeKey);
      const target = tabs[(index + direction + tabs.length) % tabs.length];
      if (target) setActiveKey(target.key);
    },
    [tabs, activeKey],
  );

  const value = useMemo(
    () => ({ tabs, activeKey, open, close, activate: setActiveKey, closeOthers, closeAll, nextTab }),
    [tabs, activeKey, open, close, closeOthers, closeAll, nextTab],
  );
  return <WorkspaceContext.Provider value={value}>{children}</WorkspaceContext.Provider>;
}

export function useWorkspace(): WorkspaceState {
  const context = useContext(WorkspaceContext);
  if (!context) throw new Error("useWorkspace must be used inside <WorkspaceProvider>");
  return context;
}
