import { api } from "./api";
import { navigation, type NavNode } from "../workspace/navigation";
import type { Tab } from "../workspace/workspace";

/**
 * إشعارات الأحداث (FR-39): طلب اعتماد ينتظرك، قرار على طلبك، تصعيد... تُحفظ في الخادم لكل مستخدم،
 * وتصل لحظياً عبر SignalR (حدث «Notification»)، وكل إشعار يحمل الشاشة التي يفتحها.
 */

export type AlertLevel = "Info" | "Success" | "Warning" | "Critical";

export interface AlertItem {
  id: string; kind: string; title: string; body: string; level: AlertLevel; screen: string | null;
  params: Record<string, string> | null; createdAtUtc: string; isRead: boolean;
}

export interface AlertFeed { unread: number; items: AlertItem[] }

export const alertsApi = {
  feed: () => api.get<AlertFeed>("/api/v1/notify/alerts?limit=30"),
  read: (id: string) => api.post<void>(`/api/v1/notify/alerts/${id}/read`),
  readAll: () => api.post<void>("/api/v1/notify/alerts/read-all"),
};

type Listener = (alert: AlertItem) => void;
const listeners = new Set<Listener>();

/** الاشتراك في الإشعارات الواردة لحظياً (إشعار منبثق، هزّة الجرس). */
export function onIncomingAlert(listener: Listener) {
  listeners.add(listener);
  return () => {
    listeners.delete(listener);
  };
}

export function emitAlert(alert: AlertItem) {
  listeners.forEach((l) => l(alert));
}

function findTitle(nodes: NavNode[], screen: string): string | null {
  for (const n of nodes) {
    if (n.screen === screen) return n.title;
    const inner = n.children ? findTitle(n.children, screen) : null;
    if (inner) return inner;
  }
  return null;
}

/** التبويب الذي يفتحه الإشعار (الشاشات متعددة النسخ تُفتح بمعرّف السجل). */
export function alertTab(alert: AlertItem): Tab | null {
  if (!alert.screen) return null;
  const id = alert.params?.id;
  return {
    key: id ? `${alert.screen}:${id}` : alert.screen,
    screen: alert.screen,
    title: findTitle(navigation, alert.screen) ?? alert.title,
    params: alert.params ?? undefined,
  };
}
