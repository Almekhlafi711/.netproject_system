import { configureApiClient } from "@smartrep/api-client";
import { ApiError, createHttpClient, type AuthResponse } from "@smartrep/shared";
import { isOffline, NO_CONNECTION_MESSAGE, reportNetwork } from "./connection";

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
 * كل طلب يمر بحارس الاتصال (ADR-0005): نتيجة كل طلب تُبلغ حالة الاتصال، فيُحجب التطبيق كله عند الانقطاع ويعود
 * تلقائياً بعده. والكتابة تُرفض فوراً دون اتصال (طبقة ثانية خلف الحاجب): لا تُخزَّن عملية لتُرسل لاحقاً.
 */
async function guarded<T>(write: boolean, call: () => Promise<T>): Promise<T> {
  if (write && isOffline()) throw new ApiError({ status: 0, title: "لا اتصال", detail: NO_CONNECTION_MESSAGE, code: "Connection.Unavailable" });
  try {
    const result = await call();
    reportNetwork(true);
    return result;
  } catch (e) {
    reportNetwork(!unreachable(e));
    throw e;
  }
}

/** القراءة (GET وHEAD) مسموحة دون اتصال لتعرض خطأها؛ وما سواها كتابة. */
const isWrite = (method: string | undefined) => !["GET", "HEAD"].includes((method ?? "GET").toUpperCase());

// الدوال المولَّدة من العقد (@smartrep/api-client، F0.6) تمر بالعميل والحارس نفسيهما
configureApiClient(<T>(url: string, init: RequestInit) => guarded(isWrite(init.method), () => http.request<T>(url, init)));

export const api = {
  ...http,
  get: <T>(path: string) => guarded(false, () => http.get<T>(path)),
  post: <T>(path: string, body?: unknown, headers?: HeadersInit) => guarded(true, () => http.post<T>(path, body, headers)),
  put: <T>(path: string, body?: unknown) => guarded(true, () => http.put<T>(path, body)),
  delete: <T>(path: string) => guarded(true, () => http.delete<T>(path)),
};
