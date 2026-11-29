import { useEffect, useMemo, useRef, useState, type ReactNode } from "react";
import { useNavigate } from "@tanstack/react-router";
import { useQuery } from "@tanstack/react-query";
import { CornerDownLeft, FilePlus2, LogOut, Megaphone, MessageCircle, Palette, Search } from "lucide-react";
import { can, Permissions } from "@smartrep/shared";
import { filterNavigation, flattenScreens, navigation } from "../workspace/navigation";
import { useWorkspace } from "../workspace/workspace";
import { Shortcuts, useShortcut } from "../workspace/shortcuts";
import { useAuth } from "../lib/auth";
import { cycleTheme } from "../lib/theme";
import { useOnlineUsers } from "../lib/realtime";
import { initials, messagesApi } from "../features/messages/messages-api";
import { requestChat } from "../features/messages/messages-screen";
import { requestNewRecord } from "../features/archive/archive-screen";
import { requestNewBroadcast } from "../features/messages/broadcasts-screen";

const OPEN_EVENT = "smartrep:command-palette";

/** فتح لوحة الأوامر من أي مكان (مثل حقل البحث في الرأس). */
export function openCommandPalette() {
  window.dispatchEvent(new Event(OPEN_EVENT));
}

interface Command {
  id: string;
  group: "الشاشات" | "إجراءات" | "الأشخاص";
  title: string;
  hint?: string;
  icon: ReactNode;
  color?: string;
  keywords?: string;
  run: () => void;
}

/**
 * لوحة الأوامر (Ctrl+K): كل شيء بالكتابة بدل التنقل بالقوائم —
 * الانتقال لأي شاشة، تنفيذ إجراء (أرشفة، إعلان، تبديل المظهر، خروج)، أو مراسلة شخص باسمه.
 * تعرض فقط ما يسمح به دور المستخدم. الأسهم للتحديد، Enter للتنفيذ، Esc للإغلاق.
 */
export function CommandPalette() {
  const { user, logout } = useAuth();
  const navigate = useNavigate();
  const { open: openTab } = useWorkspace();
  const [isOpen, setIsOpen] = useState(false);
  const [query, setQuery] = useState("");
  const [index, setIndex] = useState(0);
  const inputRef = useRef<HTMLInputElement>(null);
  const listRef = useRef<HTMLUListElement>(null);
  const online = useOnlineUsers();

  useShortcut(Shortcuts.commandPalette, () => setIsOpen((v) => !v));
  useShortcut(Shortcuts.escape, () => setIsOpen(false), { enabled: isOpen });

  useEffect(() => {
    const onOpen = () => setIsOpen(true);
    window.addEventListener(OPEN_EVENT, onOpen);
    return () => window.removeEventListener(OPEN_EVENT, onOpen);
  }, []);

  const canMessage = can(user, Permissions.notifications.messages);
  const contacts = useQuery({ queryKey: ["notify", "contacts"], queryFn: messagesApi.contacts, enabled: isOpen && canMessage, staleTime: 30_000 });

  const commands = useMemo<Command[]>(() => {
    const go = (screen: string, title: string) => openTab({ key: screen, screen, title });

    const screens: Command[] = flattenScreens(filterNavigation(navigation, (p) => can(user, p))).map((node) => {
      const Icon = node.icon;
      return {
        id: `screen:${node.id}`, group: "الشاشات", title: node.title, color: node.color,
        icon: Icon ? <Icon className="size-4" aria-hidden /> : null,
        run: () => node.screen && go(node.screen, node.title),
      };
    });

    const actions: Command[] = [];
    if (can(user, Permissions.archive.manage)) {
      actions.push({ id: "act:new-record", group: "إجراءات", title: "أرشفة مستند جديد", hint: "عقد، محضر، سند…", keywords: "جديد ارشيف", icon: <FilePlus2 className="size-4" />, color: "var(--sr-section-archive)",
        run: () => { go("archive.records", "الأرشيف المركزي"); requestNewRecord(); } });
    }
    if (can(user, Permissions.notifications.broadcast)) {
      actions.push({ id: "act:new-broadcast", group: "إجراءات", title: "إرسال إعلان", hint: "لفريقك أو فرعك", keywords: "جديد تعميم", icon: <Megaphone className="size-4" />, color: "var(--sr-section-comms)",
        run: () => { go("comms.broadcasts", "الإعلانات"); requestNewBroadcast(); } });
    }
    actions.push(
      { id: "act:theme", group: "إجراءات", title: "تبديل المظهر", hint: "حسب النظام ← داكن ← فاتح", keywords: "داكن فاتح ليلي", icon: <Palette className="size-4" />, color: "var(--sr-accent)", run: cycleTheme },
      { id: "act:logout", group: "إجراءات", title: "تسجيل الخروج", keywords: "خروج", icon: <LogOut className="size-4" />, color: "var(--sr-danger)",
        run: () => void logout().then(() => navigate({ to: "/login", search: { redirect: undefined } })) },
    );

    const people: Command[] = (contacts.data ?? []).map((c) => ({
      id: `person:${c.userId}`, group: "الأشخاص", title: `مراسلة ${c.fullName}`, hint: online.has(c.userId) ? "متصل الآن" : undefined, keywords: c.fullName,
      icon: <span className="text-[11px] font-bold">{initials(c.fullName)}</span>, color: "var(--sr-section-comms)",
      run: () => { go("comms.messages", "المحادثات"); requestChat(c.userId); },
    }));

    return [...screens, ...actions, ...people];
  }, [user, openTab, contacts.data, online, logout, navigate]);

  const results = useMemo(() => {
    const term = query.trim();
    if (!term) return commands.filter((c) => c.group !== "الأشخاص").slice(0, 12);
    return commands.filter((c) => c.title.includes(term) || c.keywords?.includes(term)).slice(0, 12);
  }, [commands, query]);

  useEffect(() => {
    if (isOpen) {
      setQuery("");
      setIndex(0);
      requestAnimationFrame(() => inputRef.current?.focus());
    }
  }, [isOpen]);

  // إبقاء العنصر المحدد ظاهراً عند التنقل بالأسهم
  useEffect(() => {
    listRef.current?.querySelector(`[data-index="${index}"]`)?.scrollIntoView({ block: "nearest" });
  }, [index]);

  const choose = (position: number) => {
    const command = results[position];
    if (!command) return;
    setIsOpen(false);
    command.run();
  };

  if (!isOpen) return null;

  return (
    <div className="animate-in fixed inset-0 z-50 grid place-items-start justify-items-center bg-slate-950/50 px-4 pt-[14vh] backdrop-blur-[2px]" onClick={() => setIsOpen(false)}>
      <div role="dialog" aria-label="لوحة الأوامر" className="animate-scale-in w-full max-w-xl overflow-hidden rounded-2xl bg-surface shadow-pop ring-1 ring-line" onClick={(e) => e.stopPropagation()}>
        <div className="flex items-center gap-3 border-b border-line px-4">
          <Search className="size-5 text-faint" aria-hidden />
          <input
            ref={inputRef}
            value={query}
            onChange={(e) => {
              setQuery(e.target.value);
              setIndex(0);
            }}
            onKeyDown={(e) => {
              if (e.key === "ArrowDown") {
                e.preventDefault();
                setIndex((i) => Math.min(i + 1, results.length - 1));
              }
              if (e.key === "ArrowUp") {
                e.preventDefault();
                setIndex((i) => Math.max(i - 1, 0));
              }
              if (e.key === "Enter") choose(index);
            }}
            placeholder="ابحث عن شاشة، إجراء، أو اسم شخص…"
            aria-label="بحث في الأوامر"
            className="h-14 w-full bg-transparent text-base text-fg outline-none placeholder:text-faint"
          />
          <kbd className="rounded-md bg-surface-alt px-1.5 py-0.5 text-[11px] text-muted">Esc</kbd>
        </div>
        <ul ref={listRef} role="listbox" className="max-h-96 overflow-auto p-2">
          {results.length === 0 && <li className="px-3 py-8 text-center text-sm text-faint">لا توجد نتائج لـ «{query}»</li>}
          {results.map((command, i) => {
            const showGroup = i === 0 || results[i - 1]!.group !== command.group;
            return (
              <li key={command.id} role="presentation">
                {showGroup && <p className="px-3 pb-1 pt-2 text-[11px] font-bold text-faint">{command.group}</p>}
                <div
                  role="option"
                  aria-selected={i === index}
                  data-index={i}
                  onMouseEnter={() => setIndex(i)}
                  onClick={() => choose(i)}
                  className={`flex cursor-pointer items-center gap-3 rounded-xl px-3 py-2.5 text-sm transition-colors ${i === index ? "bg-primary-soft text-primary" : "text-fg"}`}
                >
                  <span className="grid size-8 shrink-0 place-items-center rounded-lg" style={{ color: command.color, background: `color-mix(in srgb, ${command.color ?? "var(--sr-primary)"} 12%, transparent)` }}>
                    {command.icon ?? <MessageCircle className="size-4" />}
                  </span>
                  <span className="min-w-0 flex-1">
                    <span className="block truncate">{command.title}</span>
                    {command.hint && <span className="block truncate text-xs text-muted">{command.hint}</span>}
                  </span>
                  {i === index && <CornerDownLeft className="size-4 text-faint" aria-hidden />}
                </div>
              </li>
            );
          })}
        </ul>
        <div className="flex items-center gap-4 border-t border-line bg-surface-alt/50 px-4 py-2 text-[11px] text-faint">
          <span><kbd className="font-sans">↑↓</kbd> للتنقل</span>
          <span><kbd className="font-sans">Enter</kbd> للتنفيذ</span>
          {canMessage && <span>اكتب اسم زميل لمراسلته مباشرة</span>}
        </div>
      </div>
    </div>
  );
}
