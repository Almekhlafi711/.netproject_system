import { useSyncExternalStore } from "react";
import { onlineManager } from "@tanstack/react-query";

// ============================================================================
// حالة الاتصال بالخادم (ADR-0005): المنصة لا تعمل دون اتصال.
//  - انقطاع الشبكة أو تعذر الوصول للخادم يحجب المنصة كلها لأي مستخدم وأي دور (ConnectionGate): لا بيانات معروضة،
//    ولا تنقّل، ولا عمليات، حتى يعود الاتصال.
//  - لا تُحفظ أي بيانات عمل على الجهاز، ولا تُفتح جلسة بنسخة محلية.
//  - يعود الاتصال تلقائياً: نفحص الخادم دورياً، وعند استجابته تُرفع الحجبة وتُحدَّث البيانات من الخادم.
// ============================================================================

const PROBE_MS = 8_000;

export const NO_CONNECTION_MESSAGE = "لا يوجد اتصال بالخادم. المنصة تعمل بالاتصال فقط؛ أعد المحاولة بعد عودة الاتصال.";

/**
 * مفتاح النسخة المحلية التي كانت الإصدارات السابقة تحفظها للعمل دون اتصال. يُمحى عند كل تشغيل، فلا تبقى بيانات عمل
 * قديمة على أي جهاز سبق أن فُتحت عليه المنصة.
 */
const LEGACY_OFFLINE_KEY = "smartrep.offline.v1";

let serverDown = false;
let probeTimer: ReturnType<typeof setInterval> | null = null;
const listeners = new Set<() => void>();
const notify = () => listeners.forEach((l) => l());

/** يُستدعى بعد كل طلب: نجاح (أو رد من الخادم) = متصل، وفشل شبكة/بوابة = منقطع. */
export function reportNetwork(reachable: boolean) {
  if (reachable) {
    if (serverDown) {
      serverDown = false;
      stopProbe();
      onlineManager.setOnline(true);
      notify();
    }
    return;
  }
  if (!serverDown) {
    serverDown = true;
    onlineManager.setOnline(false);
    startProbe();
    notify();
  }
}

/** فحص خفيف: أي رد من الخادم نفسه (حتى 401/404) يعني أنه متاح؛ أخطاء البوابة والشبكة تعني الانقطاع. */
export async function probeServer(): Promise<boolean> {
  try {
    const r = await fetch("/api/v1/auth/ping", { method: "GET", cache: "no-store", credentials: "same-origin" });
    const ok = r.status < 500;
    reportNetwork(ok);
    return ok;
  } catch {
    reportNetwork(false);
    return false;
  }
}

function startProbe() {
  stopProbe();
  probeTimer = setInterval(() => void probeServer(), PROBE_MS);
}

function stopProbe() {
  if (probeTimer) clearInterval(probeTimer);
  probeTimer = null;
}

export const isOffline = () => serverDown || !onlineManager.isOnline();

const subscribe = (l: () => void) => {
  listeners.add(l);
  const off = onlineManager.subscribe(l);
  return () => {
    listeners.delete(l);
    off();
  };
};

/** هل المنصة محجوبة لانقطاع الاتصال؟ */
export function useOffline(): boolean {
  return useSyncExternalStore(subscribe, isOffline);
}

/** محو أي نسخة محلية تركتها الإصدارات السابقة على هذا الجهاز. */
export function purgeLegacyOfflineData() {
  try {
    localStorage.removeItem(LEGACY_OFFLINE_KEY);
  } catch {
    /* التخزين غير متاح: لا شيء محفوظ أصلاً */
  }
}

if (typeof window !== "undefined") {
  // المتصفح يعلن الانقطاع: نحجب فوراً، وعند العودة نتحقق أن الخادم نفسه متاح قبل رفع الحجبة
  window.addEventListener("offline", () => reportNetwork(false));
  window.addEventListener("online", () => void probeServer());
}
