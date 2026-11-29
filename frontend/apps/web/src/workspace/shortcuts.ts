import { useEffect, useRef } from "react";

/**
 * اختصارات لوحة المفاتيح الموحدة (مثل أونكس: العمل بلا فأرة).
 * الصيغة: "Ctrl+K" أو "F2" أو "Alt+ArrowLeft". تُسجَّل على مستوى النافذة،
 * وتُمنع الاختصارات المجردة (بلا Ctrl/Alt) أثناء الكتابة في حقل نص كي لا تتعارض مع الإدخال.
 */
export const Shortcuts = {
  new: "F2",
  save: "Ctrl+S",
  search: "F3",
  lookup: "F9",
  print: "Ctrl+P",
  commandPalette: "Ctrl+K",
  closeTab: "Alt+W",
  nextTab: "Ctrl+Alt+ArrowLeft", // في الواجهة العربية التالي يسار
  prevTab: "Ctrl+Alt+ArrowRight",
  first: "Ctrl+Home",
  last: "Ctrl+End",
  prev: "Alt+ArrowRight",
  next: "Alt+ArrowLeft",
  escape: "Escape",
} as const;

function matches(event: KeyboardEvent, combo: string): boolean {
  const parts = combo.split("+");
  const key = parts[parts.length - 1]!;
  const wantsCtrl = parts.includes("Ctrl");
  const wantsAlt = parts.includes("Alt");
  const wantsShift = parts.includes("Shift");
  return (
    event.key.toLowerCase() === key.toLowerCase() &&
    (event.ctrlKey || event.metaKey) === wantsCtrl &&
    event.altKey === wantsAlt &&
    event.shiftKey === wantsShift
  );
}

function isTyping(target: EventTarget | null): boolean {
  const el = target as HTMLElement | null;
  return !!el && (el.tagName === "INPUT" || el.tagName === "TEXTAREA" || el.tagName === "SELECT" || el.isContentEditable);
}

/** يربط اختصاراً بدالة طوال عمر المكوّن. المعالج الأحدث يُستخدم دائماً دون إعادة تسجيل. */
export function useShortcut(combo: string, handler: () => void, options: { enabled?: boolean } = {}) {
  const handlerRef = useRef(handler);
  handlerRef.current = handler;
  const enabled = options.enabled ?? true;

  useEffect(() => {
    if (!enabled) return;
    const onKeyDown = (event: KeyboardEvent) => {
      if (!matches(event, combo)) return;
      const bare = !event.ctrlKey && !event.metaKey && !event.altKey && !/^F\d+$/.test(event.key) && event.key !== "Escape";
      if (bare && isTyping(event.target)) return;

      // نمنع سلوك المتصفح الافتراضي (مثل Ctrl+S لحفظ الصفحة، و F3 للبحث، و Ctrl+P للطباعة)
      event.preventDefault();
      handlerRef.current();
    };
    window.addEventListener("keydown", onKeyDown);
    return () => window.removeEventListener("keydown", onKeyDown);
  }, [combo, enabled]);
}
