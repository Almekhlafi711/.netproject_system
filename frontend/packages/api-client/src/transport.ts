/**
 * الطريق الذي تمر به كل دالة مولَّدة (F0.6). يضبطه كل تطبيق مرة عند بدئه بعميل HTTP الخاص به، فتأخذ الدوال المولَّدة ما
 * تأخذه بقية الطلبات: توكن الوصول، وتجديد الجلسة، وحارس الاتصال، وتحويل الرفض إلى ApiError بسببه العربي.
 */
export type ApiTransport = <T>(url: string, init: RequestInit) => Promise<T>;

let transport: ApiTransport | undefined;

/** يضبط الطريق؛ يُستدعى مرة عند بدء التطبيق. */
export function configureApiClient(value: ApiTransport): void {
  transport = value;
}

/** ما تستدعيه الدوال المولَّدة: المسار نسبي (`/api/v1/...`) ومعه الطريقة والجسم والرؤوس. */
export function apiFetch<T>(url: string, init: RequestInit = {}): Promise<T> {
  if (!transport) {
    return Promise.reject(new Error("عميل الـ API غير مضبوط: استدعِ configureApiClient عند بدء التطبيق."));
  }

  return transport<T>(url, init);
}
