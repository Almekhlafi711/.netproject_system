import { ApiError, type ProblemDetails } from "./problem";
import type { AuthResponse } from "./auth";

/**
 * ما يختلف بين الويب والهاتف في إدارة الجلسة. كل تطبيق يمرر تنفيذه الخاص:
 *  - الويب: توكن التجديد في Cookie يرسلها المتصفح تلقائياً (credentials: "include").
 *  - الهاتف: توكن التجديد في expo-secure-store ويُرسل في جسم الطلب.
 */
export interface SessionAdapter {
  getAccessToken(): string | null;
  getDeviceId(): Promise<string>;
  /** توكن التجديد المخزن (null في الويب لأنه داخل Cookie لا تقرؤها JavaScript). */
  getRefreshToken(): Promise<string | null>;
  onSessionRenewed(auth: AuthResponse): Promise<void>;
  onSessionExpired(): void;
}

export interface HttpClientOptions {
  baseUrl: string;
  session: SessionAdapter;
  /** "include" في الويب لإرسال Cookie التجديد. */
  credentials?: RequestCredentials;
}

/**
 * عميل HTTP موحد لكل طلبات الـ API:
 *  - يضيف توكن الوصول لكل طلب.
 *  - عند 401 يجدد الجلسة مرة واحدة ثم يعيد الطلب. وإذا وصلت عدة طلبات 401 معاً،
 *    تنتظر كلها نفس عملية التجديد (single-flight)، لأن توكن التجديد دوّار ولا يصلح إلا مرة واحدة.
 *  - يحوّل أي رد فاشل إلى ApiError يحمل ProblemDetails بالسبب العربي.
 */
export function createHttpClient({ baseUrl, session, credentials = "same-origin" }: HttpClientOptions) {
  let refreshing: Promise<boolean> | null = null;

  async function refreshSession(): Promise<boolean> {
    refreshing ??= (async () => {
      try {
        const response = await fetch(`${baseUrl}/api/v1/auth/refresh`, {
          method: "POST",
          credentials,
          headers: { "Content-Type": "application/json" },
          body: JSON.stringify({
            refreshToken: await session.getRefreshToken(),
            deviceId: await session.getDeviceId(),
          }),
        });
        if (!response.ok) return false;
        await session.onSessionRenewed((await response.json()) as AuthResponse);
        return true;
      } catch {
        return false;
      } finally {
        refreshing = null;
      }
    })();
    return refreshing;
  }

  async function send(path: string, init: RequestInit, retried: boolean): Promise<Response> {
    const headers = new Headers(init.headers);
    const token = session.getAccessToken();
    if (token) headers.set("Authorization", `Bearer ${token}`);
    // الجسم JSON ما لم يُذكر غيره؛ أما FormData (رفع الملفات) فيضع المتصفح نوعها بحدودها
    if (init.body && !(init.body instanceof FormData) && !headers.has("Content-Type")) headers.set("Content-Type", "application/json");
    headers.set("Accept-Language", "ar");

    const response = await fetch(`${baseUrl}${path}`, { ...init, headers, credentials });

    if (response.status === 401 && !retried && !path.startsWith("/api/v1/auth/")) {
      if (await refreshSession()) return send(path, init, true);
      session.onSessionExpired();
    }
    return response;
  }

  async function request<T>(path: string, init: RequestInit = {}): Promise<T> {
    const response = await send(path, init, false);
    if (!response.ok) {
      const problem = (await response.json().catch(() => null)) as ProblemDetails | null;
      throw new ApiError(problem ?? { status: response.status, title: "خطأ في الخادم" });
    }
    if (response.status === 204) return undefined as T;
    return (await response.json()) as T;
  }

  return {
    request,
    refreshSession,
    get: <T>(path: string) => request<T>(path),
    post: <T>(path: string, body?: unknown, headers?: HeadersInit) =>
      request<T>(path, { method: "POST", body: body === undefined ? undefined : JSON.stringify(body), headers }),
    put: <T>(path: string, body?: unknown) =>
      request<T>(path, { method: "PUT", body: body === undefined ? undefined : JSON.stringify(body) }),
    delete: <T>(path: string) => request<T>(path, { method: "DELETE" }),
  };
}

export type HttpClient = ReturnType<typeof createHttpClient>;
