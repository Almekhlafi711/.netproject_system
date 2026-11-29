/**
 * شكل أخطاء الخادم (ProblemDetails - RFC 9457).
 * كل رفض من الخادم يأتي بهذا الشكل، مع `code` ثابت (مثل BR-06.CreditLimitExceeded)
 * و`detail` عربي جاهز للعرض للمستخدم كما هو (NFR-14: عرض سبب المنع).
 */
export interface ProblemDetails {
  status: number;
  title: string;
  detail?: string;
  code?: string;
  traceId?: string;
  /** أخطاء الحقول: اسم الحقل ← رسائل الخطأ (تُعرض بجانب كل حقل في النموذج). */
  errors?: Record<string, string[]>;
}

/** خطأ يحمل ProblemDetails، ترميه دوال الـ API عند أي رد غير ناجح. */
export class ApiError extends Error {
  readonly problem: ProblemDetails;

  constructor(problem: ProblemDetails) {
    super(problem.detail ?? problem.title);
    this.name = "ApiError";
    this.problem = problem;
  }

  get status(): number {
    return this.problem.status;
  }

  /** أول رسالة خطأ لحقل معين، أو undefined. */
  fieldError(field: string): string | undefined {
    const entry = Object.entries(this.problem.errors ?? {}).find(
      ([key]) => key.toLowerCase() === field.toLowerCase(),
    );
    return entry?.[1][0];
  }
}

/** رسالة جاهزة للعرض من أي خطأ (خطأ API أو خطأ شبكة). */
export function errorMessage(error: unknown): string {
  if (error instanceof ApiError) return error.problem.detail ?? error.problem.title;
  if (error instanceof TypeError) return "تعذر الاتصال بالخادم. تحقق من الاتصال بالإنترنت.";
  return "حدث خطأ غير متوقع.";
}
