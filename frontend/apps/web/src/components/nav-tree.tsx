import { useEffect, useMemo, useState } from "react";
import { ChevronDown, Search } from "lucide-react";
import { can } from "@smartrep/shared";
import { filterNavigation, navigation, type NavNode } from "../workspace/navigation";
import { useWorkspace } from "../workspace/workspace";
import { useAuth } from "../lib/auth";

/**
 * القائمة الجانبية للأنظمة. وضعان:
 *  - موسّع: أقسام قابلة للطي (يُفتح تلقائياً قسم الشاشة النشطة فتبقى القائمة قصيرة)، مع بحث سريع.
 *  - مطوي: أيقونات الأقسام فقط بتلميح اسمها (توفير مساحة للجداول العريضة).
 * التمييز البصري موحد: أيقونات باهتة، والعنصر النشط بخلفية زرقاء فاتحة وشريط جانبي.
 */
export function NavTree({ collapsed }: { collapsed: boolean }) {
  const { user } = useAuth();
  const { open, tabs, activeKey } = useWorkspace();
  const [query, setQuery] = useState("");

  const tree = useMemo(() => filterNavigation(navigation, (p) => can(user, p)), [user]);
  const activeScreen = tabs.find((t) => t.key === activeKey)?.screen;
  const activeGroup = tree.find((g) => g.children?.some((c) => c.screen === activeScreen))?.id;

  // الأقسام المفتوحة: قسم الشاشة النشطة يُفتح دائماً عند الانتقال إليه، والمستخدم يفتح ويغلق ما يشاء
  const [openGroups, setOpenGroups] = useState<Set<string>>(() => new Set(activeGroup ? [activeGroup] : []));
  useEffect(() => {
    if (activeGroup) setOpenGroups((cur) => (cur.has(activeGroup) ? cur : new Set(cur).add(activeGroup)));
  }, [activeGroup]);

  const visible = useMemo(() => {
    const term = query.trim();
    if (!term) return tree;
    return tree.flatMap((n) => {
      if (!n.children) return n.title.includes(term) ? [n] : [];
      const kids = n.title.includes(term) ? n.children : n.children.filter((c) => c.title.includes(term));
      return kids.length ? [{ ...n, children: kids }] : [];
    });
  }, [tree, query]);

  const openScreen = (node: NavNode) => node.screen && open({ key: node.screen, screen: node.screen, title: node.title });
  const toggle = (id: string) =>
    setOpenGroups((cur) => {
      const next = new Set(cur);
      if (!next.delete(id)) next.add(id);
      return next;
    });

  if (collapsed) {
    return (
      <nav aria-label="الأنظمة" className="flex min-h-0 flex-1 flex-col items-center gap-0.5 overflow-y-auto py-3">
        {tree.map((group) => {
          const Icon = group.icon!;
          const first = group.children?.[0] ?? group;
          const active = group.screen === activeScreen || group.id === activeGroup;
          return (
            <button
              key={group.id}
              onClick={() => openScreen(first)}
              title={group.title}
              aria-label={group.title}
              className={`relative grid size-10 place-items-center rounded-md transition ${active ? "bg-primary-soft text-primary" : "text-faint hover:bg-surface-alt hover:text-fg"}`}
            >
              {active && <span className="absolute inset-y-2 start-0 w-[3px] rounded-full bg-primary" />}
              <Icon className="size-[18px]" />
            </button>
          );
        })}
      </nav>
    );
  }

  return (
    <nav aria-label="الأنظمة" className="flex min-h-0 flex-1 flex-col">
      <div className="relative px-3 pb-2 pt-3">
        <Search className="pointer-events-none absolute start-5 top-1/2 mt-0.5 size-3.5 -translate-y-1/2 text-faint" aria-hidden />
        <input
          value={query}
          onChange={(e) => setQuery(e.target.value)}
          placeholder="بحث في الشاشات…"
          aria-label="بحث في الشاشات"
          className="h-8 w-full rounded-md border border-line bg-surface-alt pe-3 ps-8 text-[13px] text-fg outline-none placeholder:text-faint focus:border-primary focus:bg-surface"
        />
      </div>

      <ul className="min-h-0 flex-1 space-y-0.5 overflow-y-auto px-2 pb-3">
        {visible.map((group) => {
          const Icon = group.icon!;
          if (!group.children) {
            const active = activeScreen === group.screen;
            return (
              <li key={group.id}>
                <button
                  onClick={() => openScreen(group)}
                  aria-current={active ? "page" : undefined}
                  className={`relative flex w-full items-center gap-3 rounded-md px-3 py-2 text-[13px] transition ${
                    active ? "bg-primary-soft font-semibold text-primary" : "font-medium text-muted hover:bg-surface-alt hover:text-fg"
                  }`}
                >
                  {active && <span className="absolute inset-y-[20%] start-0 w-[3px] rounded-full bg-primary" />}
                  <Icon className={`size-[18px] shrink-0 ${active ? "text-primary" : "text-faint"}`} aria-hidden />
                  {group.title}
                </button>
              </li>
            );
          }

          const isOpen = !!query || openGroups.has(group.id);
          const groupActive = group.id === activeGroup;
          return (
            <li key={group.id}>
              <button
                onClick={() => toggle(group.id)}
                aria-expanded={isOpen}
                className={`flex w-full items-center gap-3 rounded-md px-3 py-2 text-[13px] transition hover:bg-surface-alt ${
                  groupActive ? "font-semibold text-fg" : "font-medium text-muted hover:text-fg"
                }`}
              >
                <Icon className={`size-[18px] shrink-0 ${groupActive ? "text-primary" : "text-faint"}`} aria-hidden />
                <span className="flex-1 truncate text-start">{group.title}</span>
                <ChevronDown className={`size-3.5 shrink-0 text-faint transition-transform duration-150 ${isOpen ? "rotate-180" : ""}`} aria-hidden />
              </button>

              {isOpen && (
                <ul className="animate-in mb-1 mt-0.5 space-y-px">
                  {group.children.map((node) => {
                    const active = activeScreen === node.screen;
                    return (
                      <li key={node.id}>
                        <button
                          onClick={() => openScreen(node)}
                          aria-current={active ? "page" : undefined}
                          className={`flex w-full items-center gap-2.5 rounded-md py-[7px] pe-3 ps-10 text-[13px] transition ${
                            active ? "bg-primary-soft font-semibold text-primary" : "text-muted hover:bg-surface-alt hover:text-fg"
                          }`}
                        >
                          <span className={`size-[5px] shrink-0 rounded-full ${active ? "bg-primary" : "bg-line-strong"}`} aria-hidden />
                          <span className="truncate">{node.title}</span>
                        </button>
                      </li>
                    );
                  })}
                </ul>
              )}
            </li>
          );
        })}
      </ul>
    </nav>
  );
}
