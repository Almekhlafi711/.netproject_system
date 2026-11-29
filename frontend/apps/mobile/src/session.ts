import * as SecureStore from "expo-secure-store";
import { Platform } from "react-native";
import { createHttpClient, type AuthResponse } from "@smartrep/shared";

/**
 * جلسة الهاتف:
 *  - توكن الوصول في الذاكرة فقط.
 *  - توكن التجديد في التخزين الآمن للنظام (Keychain في iOS، و Keystore في Android)،
 *    وهو مشفّر بمفتاح الجهاز فلا تقرؤه التطبيقات الأخرى ولا يُنسخ في النسخ الاحتياطية.
 *  - معرّف الجهاز يُولَّد مرة واحدة ويُحفظ؛ الخادم يربط به توكن التجديد ويسمح للمسؤول بحظره عند فقدان الهاتف.
 */
const REFRESH_KEY = "smartrep.refreshToken";
const DEVICE_KEY = "smartrep.deviceId";

let accessToken: string | null = null;
const listeners = new Set<(auth: AuthResponse | null) => void>();

export const platform = Platform.OS === "ios" ? "ios" : "android";

export function onSessionChange(listener: (auth: AuthResponse | null) => void) {
  listeners.add(listener);
  return () => {
    listeners.delete(listener);
  };
}

export async function saveSession(auth: AuthResponse | null) {
  accessToken = auth?.accessToken ?? null;
  if (auth?.refreshToken) {
    await SecureStore.setItemAsync(REFRESH_KEY, auth.refreshToken);
  } else if (!auth) {
    await SecureStore.deleteItemAsync(REFRESH_KEY);
  }
  listeners.forEach((listener) => listener(auth));
}

export async function getDeviceId(): Promise<string> {
  let id = await SecureStore.getItemAsync(DEVICE_KEY);
  if (!id) {
    id = globalThis.crypto?.randomUUID?.() ?? `${Date.now()}-${Math.random().toString(36).slice(2)}`;
    await SecureStore.setItemAsync(DEVICE_KEY, id);
  }
  return id;
}

/** عنوان الخادم من متغير البيئة EXPO_PUBLIC_API_URL (عنوان IP جهاز التطوير على نفس الشبكة). */
const baseUrl = process.env.EXPO_PUBLIC_API_URL ?? "http://192.168.1.10:5101";

export const api = createHttpClient({
  baseUrl,
  session: {
    getAccessToken: () => accessToken,
    getDeviceId,
    getRefreshToken: () => SecureStore.getItemAsync(REFRESH_KEY),
    onSessionRenewed: (auth) => saveSession(auth),
    onSessionExpired: () => void saveSession(null),
  },
});

/** الخروج: إبطال توكن التجديد في الخادم (وعائلته كلها)، ثم حذفه من التخزين الآمن. */
export async function logout() {
  const refreshToken = await SecureStore.getItemAsync(REFRESH_KEY);
  await api.post("/api/v1/auth/logout", { refreshToken }).catch(() => undefined);
  await saveSession(null);
}
