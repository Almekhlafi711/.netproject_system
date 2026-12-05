import { createContext, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from "react";
import { can, Permissions, type AuthResponse, type UserProfile } from "@smartrep/shared";
import { api, getDeviceId, onSessionChange, setSession } from "./api";
import { probeServer, useOffline } from "./connection";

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
  // لا جلسة دون الخادم (ADR-0005): إن كان غير متاح يحجب ConnectionGate المنصة حتى يعود.
  // فشل التجديد قد يعني انتهاء الجلسة أو انقطاع الخادم؛ الفحص يفرّق بينهما فيظهر الحاجب بدل شاشة الدخول عند الانقطاع.
  useEffect(() => {
    (async () => {
      if (!(await api.refreshSession())) await probeServer();
    })().finally(() => setIsRestoring(false));
  }, []);

  // عاد الاتصال ولا مستخدم: ربما تعذر التجديد عند فتح الصفحة بسبب الانقطاع لا لانتهاء الجلسة، فنعيده من الخادم
  const offline = useOffline();
  useEffect(() => {
    if (offline || user || isRestoring) return;
    void api.refreshSession();
  }, [offline, user, isRestoring]);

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

/**
 * هل يرى المستخدم التكلفة والهامش وقيمة المخزون (F3.13)؟ الخادم يحذف حقولها لمن لا يملك catalog.cost.read، فالواجهة تخفي
 * أعمدتها وبطاقاتها كلها بدل عرض «—» في مكانها.
 */
export function useCanSeeCost(): boolean {
  return can(useAuth().user, Permissions.catalog.costRead);
}

/** الربحية مبنية على التكلفة: الخادم يغلق نقاط /profit دون catalog.cost.read (F3.13)، فلا تكفي قراءة الربحية وحدها. */
export function canSeeProfit(user: UserProfile | null | undefined): boolean {
  return can(user, Permissions.profitability.read) && can(user, Permissions.catalog.costRead);
}
