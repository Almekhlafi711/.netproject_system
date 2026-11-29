import { useSyncExternalStore } from "react";
import { dehydrate, hydrate, onlineManager, type DehydratedState, type QueryClient } from "@tanstack/react-query";
import type { UserProfile } from "@smartrep/shared";

// ============================================================================
// الاستعلام دون اتصال (FR-41، BR-20): عند انقطاع الشبكة أو تعذر الوصول للخادم تعمل الواجهة «قراءة فقط»:
//  - تبقى البيانات المحمّلة معروضة (TanStack Query يوقف الجلب بدل أن يُفرغ الشاشات بالأخطاء).
//  - آخر نسخة من البيانات تُحفظ محلياً لكل مستخدم، فتفتح الصفحة بعد إعادة التحميل على آخر ما رآه.
//  - أي عملية كتابة (بيع، تحصيل، حفظ، اعتماد) تُرفض فوراً برسالة واضحة، ولا تُخزَّن لتُرسل لاحقاً: المستندات
//    المالية لا تُنشأ دون تحقق الخادم من الائتمان والمخزون والترقيم.
// يعود الاتصال تلقائياً: نفحص الخادم دورياً، وعند استجابته تُستأنف الاستعلامات المتوقفة وتُحدَّث.
// ============================================================================

const KEY = "smartrep.offline.v1";
/** حد حجم النسخة المحلية (localStorage يتسع لنحو 5MB لكل أصل). */
const MAX_BYTES = 3_000_000;
const PROBE_MS = 8_000;

export const OFFLINE_MESSAGE = "أنت في وضع القراءة فقط لانقطاع الاتصال بالخادم. أعد المحاولة بعد عودة الاتصال.";

interface Snapshot { userId: string; user: UserProfile; savedAt: number; state: DehydratedState }

// ---------- حالة الاتصال ----------

let serverDown = false;
let probeTimer: ReturnType<typeof setInterval> | null = null;
let lastOnlineAt = Date.now();
const listeners = new Set<() => void>();
const notify = () => listeners.forEach((l) => l());

/** يُستدعى بعد كل طلب: نجاح (أو رد من الخادم) = متصل، وفشل شبكة/بوابة = منقطع. */
export function reportNetwork(reachable: boolean) {
  if (reachable) {
    lastOnlineAt = Date.now();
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

/** حالة الاتصال للواجهات (الشريط العلوي والأزرار). */
export function useOffline(): { offline: boolean; lastOnlineAt: number; savedAt: number | null } {
  const offline = useSyncExternalStore(subscribe, isOffline);
  return { offline, lastOnlineAt, savedAt: offline ? lastSavedAt() : null };
}

if (typeof window !== "undefined") {
  // المتصفح يعلن الانقطاع: نوقف الاستعلامات فوراً، وعند العودة نتحقق أن الخادم نفسه متاح
  window.addEventListener("offline", () => reportNetwork(false));
  window.addEventListener("online", () => void probeServer());
}

// ---------- النسخة المحلية ----------

function readSnapshot(): Snapshot | null {
  try {
    const raw = localStorage.getItem(KEY);
    return raw ? (JSON.parse(raw) as Snapshot) : null;
  } catch {
    return null;
  }
}

function lastSavedAt(): number | null {
  return readSnapshot()?.savedAt ?? null;
}

/** مستخدم آخر جلسة محفوظة (لفتح الواجهة قراءة فقط إن تعذر تجديد الجلسة لانقطاع الخادم). */
export const offlineUser = (): UserProfile | null => readSnapshot()?.user ?? null;

/** تعبئة الذاكرة من النسخة المحلية لهذا المستخدم فقط (لا تختلط بيانات مستخدمَين على الجهاز نفسه). */
export function restoreSnapshot(client: QueryClient, userId: string) {
  const snap = readSnapshot();
  if (snap?.userId === userId) hydrate(client, snap.state);
}

export function clearSnapshot() {
  try {
    localStorage.removeItem(KEY);
  } catch {
    /* التخزين غير متاح: لا شيء نحذفه */
  }
}

/**
 * حفظ دوري لما في الذاكرة من استعلامات ناجحة (بعد كل تحديث بمهلة قصيرة)، الأحدث أولاً حتى حد الحجم.
 * يعيد دالة الإيقاف.
 */
export function startPersistence(client: QueryClient, currentUser: () => UserProfile | null): () => void {
  let timer: ReturnType<typeof setTimeout> | null = null;

  const save = () => {
    timer = null;
    const user = currentUser();
    if (!user || isOffline()) return;
    const state = dehydrate(client, { shouldDehydrateQuery: (q) => q.state.status === "success" && q.state.data !== undefined });
    const queries = [...state.queries].sort((a, b) => b.state.dataUpdatedAt - a.state.dataUpdatedAt);
    const kept: typeof queries = [];
    let size = 0;
    for (const q of queries) {
      const bytes = JSON.stringify(q).length;
      if (bytes > MAX_BYTES / 4 || size + bytes > MAX_BYTES) continue;
      kept.push(q);
      size += bytes;
    }
    try {
      localStorage.setItem(KEY, JSON.stringify({ userId: user.id, user, savedAt: Date.now(), state: { mutations: [], queries: kept } } satisfies Snapshot));
    } catch {
      /* امتلأ التخزين: نكتفي بالذاكرة */
    }
  };

  const unsubscribe = client.getQueryCache().subscribe((e) => {
    if (e.type === "updated" && e.action.type === "success" && !timer) timer = setTimeout(save, 2_000);
  });
  return () => {
    unsubscribe();
    if (timer) clearTimeout(timer);
  };
}
