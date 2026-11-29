import { createContext, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from "react";
import type { AuthResponse, UserProfile } from "@smartrep/shared";
import { api, getDeviceId, onSessionChange, setSession } from "./api";
import { clearSnapshot, offlineUser, probeServer, useOffline } from "./offline";

interface AuthState {
  user: UserProfile | null;
  /** true أثناء محاولة استعادة الجلسة عند فتح الصفحة. */
  isRestoring: boolean;
  login: (userName: string, password: string) => Promise<UserProfile>;
  /** دخول سريع بحساب عرض (يعمل فقط حين يفعّله الخادم في بيئة التطوير). */
  loginAs: (userName: string) => Promise<UserProfile>;
  logout: () => Promise<void>;
}

const AuthContext = createContext<AuthState | null>(null);

export function AuthProvider({ children }: { children: ReactNode }) {
  const [user, setUser] = useState<UserProfile | null>(null);
  const [isRestoring, setIsRestoring] = useState(true);

  // أي تغيير في الجلسة (دخول، تجديد، انتهاء) يحدّث المستخدم في الواجهة
  useEffect(() => onSessionChange((auth) => setUser(auth?.user ?? null)), []);

  // عند فتح الصفحة: نحاول تجديداً صامتاً عبر Cookie التجديد، فلا يعيد المستخدم الدخول مع كل تحديث للصفحة.
  // إن تعذر لأن الخادم غير متاح (لا لأن الجلسة انتهت) نفتح قراءة فقط بآخر نسخة محفوظة لآخر مستخدم (FR-41).
  const [readOnlySession, setReadOnlySession] = useState(false);
  useEffect(() => {
    (async () => {
      const renewed = await api.refreshSession();
      if (!renewed && !(await probeServer())) {
        const cached = offlineUser();
        if (cached) {
          setUser(cached);
          setReadOnlySession(true);
        }
      }
    })().finally(() => setIsRestoring(false));
  }, []);

  // عاد الاتصال بعد فتح قراءة فقط: نجدد الجلسة فعلياً، فإن كانت انتهت يعود المستخدم لشاشة الدخول
  const { offline } = useOffline();
  useEffect(() => {
    if (!readOnlySession || offline) return;
    setReadOnlySession(false);
    void api.refreshSession().then((ok) => !ok && setSession(null));
  }, [readOnlySession, offline]);

  const login = useCallback(async (userName: string, password: string) => {
    const auth = await api.post<AuthResponse>("/api/v1/auth/login", {
      userName,
      password,
      deviceId: getDeviceId(),
      deviceName: navigator.userAgent.slice(0, 150),
      platform: "web",
    });
    setSession(auth);
    return auth.user;
  }, []);

  const loginAs = useCallback(async (userName: string) => {
    const auth = await api.post<AuthResponse>("/api/v1/auth/demo-login", {
      userName,
      deviceId: getDeviceId(),
      deviceName: navigator.userAgent.slice(0, 150),
    });
    setSession(auth);
    return auth.user;
  }, []);

  const logout = useCallback(async () => {
    await api.post("/api/v1/auth/logout", {}).catch(() => undefined);
    // الخروج الصريح يمحو النسخة المحلية: لا تبقى بيانات العمل على جهاز قد يستخدمه غيره
    clearSnapshot();
    setSession(null);
  }, []);

  const value = useMemo(() => ({ user, isRestoring, login, loginAs, logout }), [user, isRestoring, login, loginAs, logout]);
  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}

export function useAuth(): AuthState {
  const context = useContext(AuthContext);
  if (!context) throw new Error("useAuth must be used inside <AuthProvider>");
  return context;
}
