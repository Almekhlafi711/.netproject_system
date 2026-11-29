import { useSyncExternalStore } from "react";

export type ThemeChoice = "system" | "light" | "dark";
const KEY = "smartrep.theme";

/**
 * اختيار المظهر: يتبع النظام افتراضياً، ويحفظ اختيار المستخدم في المتصفح (تفضيل شخصي فقط).
 * الوصول للتخزين محاط بـ try لأن بعض المتصفحات تمنعه (الوضع الخاص) فلا ينكسر التطبيق.
 * الحالة مشتركة بين كل المكونات (زر الرأس، لوحة الأوامر...) فتتحدث معاً.
 */
function read(): ThemeChoice {
  try {
    const value = localStorage.getItem(KEY);
    return value === "light" || value === "dark" ? value : "system";
  } catch {
    return "system";
  }
}

function apply(choice: ThemeChoice) {
  const root = document.documentElement;
  if (choice === "system") root.removeAttribute("data-theme");
  else root.setAttribute("data-theme", choice);
}

let current: ThemeChoice = "system";
const listeners = new Set<() => void>();

/** يُستدعى قبل عرض التطبيق لتجنب وميض المظهر الخاطئ. */
export function initTheme() {
  current = read();
  apply(current);
}

/** التنقل بين: حسب النظام ← داكن ← فاتح. */
export function cycleTheme() {
  setTheme(current === "system" ? "dark" : current === "dark" ? "light" : "system");
}

/** اختيار مظهر محدد (من صفحة الإعدادات). */
export function setTheme(next: ThemeChoice) {
  try {
    if (next === "system") localStorage.removeItem(KEY);
    else localStorage.setItem(KEY, next);
  } catch {
    // التخزين غير متاح: يبقى الاختيار لهذه الجلسة فقط
  }
  current = next;
  apply(next);
  listeners.forEach((l) => l());
}

function subscribe(listener: () => void) {
  listeners.add(listener);
  return () => {
    listeners.delete(listener);
  };
}

export function useTheme() {
  const choice = useSyncExternalStore(subscribe, () => current);
  return { choice, cycle: cycleTheme, set: setTheme };
}
