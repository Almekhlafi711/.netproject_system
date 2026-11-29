import { ApiError, createHttpClient, type AuthResponse } from "@smartrep/shared";
import { isOffline, OFFLINE_MESSAGE, reportNetwork } from "./offline";

/**
 * حالة الجلسة في الويب:
 *  - توكن الوصول في متغير بالذاكرة فقط (لا localStorage)، فلا تستطيع أي سكربت خبيث قراءته من التخزين.
 *  - توكن التجديد في Cookie محمية (HttpOnly) يديرها المتصفح والخادم، ولا تراها JavaScript أبداً.
 * عند إعادة تحميل الصفحة يضيع توكن الوصول، فنطلب واحداً جديداً بتجديد صامت عبر الـ Cookie.
 */
let accessToken: string | null = null;
const listeners = new Set<(auth: AuthResponse | null) => void>();

export function setSession(auth: AuthResponse | null) {
  accessToken = auth?.accessToken ?? null;
  listeners.forEach((listener) => listener(auth));
}

/** توكن الوصول الحالي (لطلبات لا تمر بعميل JSON، مثل رفع الملفات). */
export function getAccessToken() {
  return accessToken;
}

export function onSessionChange(listener: (auth: AuthResponse | null) => void) {
  listeners.add(listener);
  return () => {
    listeners.delete(listener);
  };
}

/** معرّف ثابت للمتصفح يربط به الخادم توكن التجديد (ليس سراً، لذا يجوز حفظه في localStorage). */
export function getDeviceId(): string {
  const key = "smartrep.deviceId";
  let id = localStorage.getItem(key);
  if (!id) {
    id = crypto.randomUUID();
    localStorage.setItem(key, id);
  }
  return id;
}

const http = createHttpClient({
  baseUrl: "",
  credentials: "same-origin",
  session: {
    getAccessToken: () => accessToken,
    getDeviceId: async () => getDeviceId(),
    getRefreshToken: async () => null,
    onSessionRenewed: async (auth) => setSession(auth),
    onSessionExpired: () => setSession(null),
  },
});

/** أخطاء تعني أن الخادم غير متاح (لا رفضاً منه): خطأ شبكة، أو بوابة/وكيل لا يصل إليه. */
const unreachable = (e: unknown) => e instanceof TypeError || (e instanceof ApiError && [502, 503, 504].includes(e.status));

/**
 * كل طلب يمر بحارس الاتصال (FR-41): الكتابة تُرفض فوراً في وضع القراءة فقط برسالة واضحة بدل أن تعلق،
 * ونتيجة كل طلب تُبلغ حالة الاتصال فيدخل التطبيق وضع القراءة فقط أو يخرج منه تلقائياً.
 */
async function guarded<T>(write: boolean, call: () => Promise<T>): Promise<T> {
  if (write && isOffline()) throw new ApiError({ status: 0, title: "لا اتصال", detail: OFFLINE_MESSAGE, code: "FR-41.Offline" });
  try {
    const result = await call();
    reportNetwork(true);
    return result;
  } catch (e) {
    reportNetwork(!unreachable(e));
    throw e;
  }
}

export const api = {
  ...http,
  get: <T>(path: string) => guarded(false, () => http.get<T>(path)),
  post: <T>(path: string, body?: unknown, headers?: HeadersInit) => guarded(true, () => http.post<T>(path, body, headers)),
  put: <T>(path: string, body?: unknown) => guarded(true, () => http.put<T>(path, body)),
  delete: <T>(path: string) => guarded(true, () => http.delete<T>(path)),
};
