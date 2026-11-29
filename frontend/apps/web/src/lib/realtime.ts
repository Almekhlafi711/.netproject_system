import { useSyncExternalStore } from "react";
import { HubConnectionBuilder, HubConnectionState, LogLevel, type HubConnection } from "@microsoft/signalr";
import type { QueryClient } from "@tanstack/react-query";
import { getAccessToken } from "./api";
import type { ChatMessage, MessagesPage } from "../features/messages/messages-api";
import { emitAlert, type AlertFeed, type AlertItem } from "./alerts";

// ============================================================================
// الاتصال اللحظي (SignalR) بالخادم: رسائل فورية، إشعار القراءة، «يكتب الآن…»، ومن المتصل.
// الأحداث تُحدِّث ذاكرة React Query مباشرة، فتتحدث كل الشاشات المفتوحة دون طلبات إضافية.
// ============================================================================

/** مخزن صغير قابل للاشتراك يعمل مع useSyncExternalStore. */
function createStore<T>(initial: T) {
  let state = initial;
  const listeners = new Set<() => void>();
  return {
    get: () => state,
    set: (next: T) => {
      state = next;
      listeners.forEach((l) => l());
    },
    subscribe: (l: () => void) => {
      listeners.add(l);
      return () => {
        listeners.delete(l);
      };
    },
  };
}

export type ConnectionStatus = "connected" | "reconnecting" | "disconnected";

const statusStore = createStore<ConnectionStatus>("disconnected");
const onlineStore = createStore<ReadonlySet<string>>(new Set());
const typingStore = createStore<Readonly<Record<string, string>>>({}); // conversationId ← userId
const typingTimers = new Map<string, ReturnType<typeof setTimeout>>();

let connection: HubConnection | null = null;
let viewingConversation: string | null = null;

type MessageListener = (message: ChatMessage) => void;
const messageListeners = new Set<MessageListener>();

/** الشاشة المفتوحة حالياً (لا نعرض إشعاراً منبثقاً لرسالة يراها المستخدم أمامه). */
export function setViewingConversation(id: string | null) {
  viewingConversation = id;
}

type SessionListener = (reason: string) => void;
const sessionListeners = new Set<SessionListener>();

/**
 * «تغيّرت صلاحياتك أو نطاقك» من الخادم (منح أو سحب صلاحية من دورك، نقلك لفريق آخر، إيقاف حسابك):
 * الواجهة تجدد الجلسة فوراً فتظهر الشاشات الممنوحة وتختفي المسحوبة دون إعادة دخول.
 */
export function onSessionChanged(listener: SessionListener) {
  sessionListeners.add(listener);
  return () => {
    sessionListeners.delete(listener);
  };
}

/** الاشتراك في الرسائل الواردة (لإشعار منبثق أو تحريك جرس الرأس). */
export function onIncomingMessage(listener: MessageListener) {
  messageListeners.add(listener);
  return () => {
    messageListeners.delete(listener);
  };
}

export function startRealtime(queryClient: QueryClient, meId: string): () => void {
  const conn = new HubConnectionBuilder()
    .withUrl("/hubs/notifications", { accessTokenFactory: () => getAccessToken() ?? "" })
    .withAutomaticReconnect([0, 2000, 5000, 10000, 30000])
    .configureLogging(LogLevel.Warning)
    .build();
  connection = conn;

  conn.on("MessagePosted", (incoming: ChatMessage) => {
    const message = { ...incoming, isMine: incoming.senderId === meId };

    // إضافة الرسالة لنافذة المحادثة إن كانت محمّلة (مع منع التكرار)
    queryClient.setQueryData<MessagesPage>(["notify", "messages", message.conversationId], (page) =>
      page && !page.items.some((m) => m.id === message.id)
        ? { ...page, items: [...page.items.filter((m) => !(m.id.startsWith("temp-") && m.body === message.body && message.isMine)), message] }
        : page,
    );
    void queryClient.invalidateQueries({ queryKey: ["notify", "contacts"] });
    void queryClient.invalidateQueries({ queryKey: ["notify", "broadcasts"] });
    void queryClient.invalidateQueries({ queryKey: ["notify", "unread"] });

    // انتهاء «يكتب الآن» لمن أرسل
    clearTyping(message.conversationId);

    if (!message.isMine && viewingConversation !== message.conversationId) {
      messageListeners.forEach((l) => l(message));
    }
  });

  conn.on("ConversationRead", (conversationId: string, _readerId: string, readAtUtc: string) => {
    const at = new Date(readAtUtc).getTime();
    queryClient.setQueryData<MessagesPage>(["notify", "messages", conversationId], (page) =>
      page && {
        ...page,
        items: page.items.map((m) => (m.isMine && new Date(m.sentAtUtc).getTime() <= at ? { ...m, isRead: true } : m)),
      },
    );
  });

  conn.on("PresenceChanged", (userId: string, online: boolean) => {
    const next = new Set(onlineStore.get());
    if (online) next.add(userId);
    else next.delete(userId);
    onlineStore.set(next);
  });

  conn.on("Typing", (conversationId: string, userId: string) => {
    typingStore.set({ ...typingStore.get(), [conversationId]: userId });
    clearTimeout(typingTimers.get(conversationId));
    typingTimers.set(conversationId, setTimeout(() => clearTyping(conversationId), 3500));
  });

  // إشعار حدث (اعتماد، قرار، تصعيد): يُضاف لرأس قائمة الجرس، وتُحدَّث الشاشات المعنية فوراً
  conn.on("SessionChanged", (payload: { reason?: string } | null) => {
    sessionListeners.forEach((l) => l(payload?.reason ?? ""));
  });

  conn.on("Notification", (alert: AlertItem) => {
    queryClient.setQueryData<AlertFeed>(["notify", "alerts"], (feed) =>
      feed ? { unread: feed.unread + 1, items: [alert, ...feed.items.filter((a) => a.id !== alert.id)].slice(0, 30) } : feed);
    void queryClient.invalidateQueries({ queryKey: ["gov", "approvals"] });
    if (alert.kind.startsWith("approval")) {
      void queryClient.invalidateQueries({ queryKey: ["sales"] });
      void queryClient.invalidateQueries({ queryKey: ["field"] });
    }
    emitAlert(alert);
  });

  conn.onreconnecting(() => statusStore.set("reconnecting"));
  conn.onreconnected(async () => {
    statusStore.set("connected");
    // ما فاتنا أثناء الانقطاع
    await queryClient.invalidateQueries({ queryKey: ["notify"] });
    await refreshOnline(conn);
  });
  conn.onclose(() => statusStore.set("disconnected"));

  let stopped = false;
  let retry: ReturnType<typeof setTimeout> | undefined;
  const start = async () => {
    try {
      await conn.start();
      statusStore.set("connected");
      await refreshOnline(conn);
    } catch {
      statusStore.set("disconnected");
      if (!stopped) retry = setTimeout(() => void start(), 5000);
    }
  };
  // البدء بعد دورة واحدة: في وضع التطوير يركّب React المكوّن ثم يفكّه ثم يركّبه فوراً (StrictMode)،
  // فيُلغى البدء الأول قبل أن يفتح اتصالاً نقطعه أثناء التفاوض
  retry = setTimeout(() => void start(), 0);

  return () => {
    stopped = true;
    clearTimeout(retry);
    connection = null;
    void conn.stop();
    onlineStore.set(new Set());
    statusStore.set("disconnected");
  };
}

async function refreshOnline(conn: HubConnection) {
  try {
    const ids = await conn.invoke<string[]>("GetOnlineUsers");
    onlineStore.set(new Set(ids));
  } catch {
    // ليس حرجاً: تُحدَّث الحالة مع الأحداث القادمة
  }
}

function clearTyping(conversationId: string) {
  const current = typingStore.get();
  if (!(conversationId in current)) return;
  const { [conversationId]: _removed, ...rest } = current;
  typingStore.set(rest);
}

let lastTypingSent = 0;

/** إشعار الطرف الآخر أنني أكتب (مرة كل ثانيتين كحد أقصى لتقليل الحركة على الشبكة). */
export function sendTyping(conversationId: string) {
  const now = Date.now();
  if (now - lastTypingSent < 2000 || connection?.state !== HubConnectionState.Connected) return;
  lastTypingSent = now;
  void connection.invoke("Typing", conversationId).catch(() => undefined);
}

export const useConnectionStatus = () => useSyncExternalStore(statusStore.subscribe, statusStore.get);
export const useOnlineUsers = () => useSyncExternalStore(onlineStore.subscribe, onlineStore.get);
export const useIsOnline = (userId: string | null | undefined) => {
  const online = useOnlineUsers();
  return !!userId && online.has(userId);
};
export const useTypingUser = (conversationId: string | null) => {
  const typing = useSyncExternalStore(typingStore.subscribe, typingStore.get);
  return conversationId ? (typing[conversationId] ?? null) : null;
};

/** صوت تنبيه قصير ولطيف مولَّد برمجياً (بلا ملفات صوتية). */
export function playChime() {
  try {
    const ctx = new AudioContext();
    const osc = ctx.createOscillator();
    const gain = ctx.createGain();
    osc.type = "sine";
    osc.frequency.setValueAtTime(880, ctx.currentTime);
    osc.frequency.exponentialRampToValueAtTime(1320, ctx.currentTime + 0.12);
    gain.gain.setValueAtTime(0.0001, ctx.currentTime);
    gain.gain.exponentialRampToValueAtTime(0.08, ctx.currentTime + 0.02);
    gain.gain.exponentialRampToValueAtTime(0.0001, ctx.currentTime + 0.35);
    osc.connect(gain).connect(ctx.destination);
    osc.start();
    osc.stop(ctx.currentTime + 0.36);
    osc.onended = () => void ctx.close();
  } catch {
    // المتصفح يمنع الصوت قبل أول تفاعل للمستخدم: نتجاهل بهدوء
  }
}
