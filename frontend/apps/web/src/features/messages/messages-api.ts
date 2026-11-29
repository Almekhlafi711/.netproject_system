import { api } from "../../lib/api";
import { LOCALE } from "../../lib/format";

// أنواع واجهة المراسلات (مطابقة لـ MessagingModels.cs في الخادم)

export type Priority = "Normal" | "High" | "Urgent";
export type Audience = "Team" | "Branch" | "Company" | "Selected";

export interface Contact {
  userId: string;
  fullName: string;
  roles: string[];
  conversationId: string | null;
  unreadCount: number;
  lastMessageAtUtc: string | null;
  lastMessagePreview: string | null;
  lastMessageIsMine: boolean;
}

export interface Broadcast {
  conversationId: string;
  subject: string;
  audience: string;
  senderId: string;
  senderName: string;
  recipientsCount: number;
  unreadCount: number;
  lastMessageAtUtc: string;
  lastMessagePreview: string | null;
}

export interface ChatMessage {
  id: string;
  conversationId: string;
  senderId: string;
  senderName: string;
  body: string;
  priority: Priority;
  sentAtUtc: string;
  isMine: boolean;
  isRead: boolean;
}

export interface MessagesPage {
  conversationId: string;
  items: ChatMessage[];
  hasMore: boolean;
}

export const messagesApi = {
  contacts: () => api.get<Contact[]>("/api/v1/notify/contacts"),
  broadcasts: () => api.get<Broadcast[]>("/api/v1/notify/broadcasts"),
  messages: (conversationId: string) => api.get<MessagesPage>(`/api/v1/notify/conversations/${conversationId}/messages?take=100`),
  send: (body: { conversationId?: string; recipientId?: string; body: string; priority: Priority }) =>
    api.post<ChatMessage>("/api/v1/notify/messages", body),
  markRead: (conversationId: string) => api.post<void>(`/api/v1/notify/conversations/${conversationId}/read`),
  createBroadcast: (body: { subject: string; body: string; priority: Priority; audience: Audience; recipientIds?: string[] }) =>
    api.post<string>("/api/v1/notify/broadcasts", body),
};

export const roleLabels: Record<string, string> = {
  SalesRep: "مندوب",
  FieldSupervisor: "مشرف",
  SalesManager: "مدير مبيعات",
  FinanceManager: "مدير مالي",
  WarehouseKeeper: "أمين مستودع",
  GeneralManager: "مدير عام",
  SystemAdmin: "مسؤول نظام",
  ItAdmin: "مسؤول تقنية",
};

/**
 * الأحرف الأولى للصورة الرمزية: نتجاهل ما بين الأقواس، ونحذف «ال» من بداية الكلمة
 * (وإلا يصبح «المدير العام» = «اا»).
 */
export function initials(name: string): string {
  return name
    .replace(/\(.*?\)/g, "")
    .trim()
    .split(/\s+/)
    .filter(Boolean)
    .map((w) => w.replace(/^ال(?=.)/, "")[0])
    .slice(0, 2)
    .join("");
}

/** «اليوم» / «أمس» / تاريخ كامل، لفواصل الأيام في المحادثة. */
export function dayLabel(iso: string): string {
  const d = new Date(iso);
  const today = new Date();
  const startOf = (x: Date) => new Date(x.getFullYear(), x.getMonth(), x.getDate()).getTime();
  const diff = (startOf(today) - startOf(d)) / 86_400_000;
  if (diff === 0) return "اليوم";
  if (diff === 1) return "أمس";
  return d.toLocaleDateString(LOCALE, { day: "numeric", month: "long", year: "numeric" });
}

export const timeOf = (iso: string) => new Date(iso).toLocaleTimeString(LOCALE, { hour: "2-digit", minute: "2-digit" });
