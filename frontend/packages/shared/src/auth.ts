/** بيانات المستخدم كما يعيدها الخادم بعد الدخول ومن /auth/me. */
export interface UserProfile {
  id: string;
  userName: string;
  fullName: string;
  roles: string[];
  permissions: string[];
  scopeLevel: "None" | "Own" | "Team" | "Warehouse" | "Branch" | "Company";
  companyId: string | null;
  branchId: string | null;
  teamId: string | null;
  warehouseId: string | null;
  mustChangePassword: boolean;
}

export interface AuthResponse {
  accessToken: string;
  accessTokenExpiresAtUtc: string;
  /** null في الويب (يُرسل في Cookie آمنة)، وقيمة في الهاتف (تُحفظ في التخزين الآمن). */
  refreshToken: string | null;
  refreshTokenExpiresAtUtc: string;
  user: UserProfile;
}

export type Platform = "web" | "android" | "ios";

/**
 * هل يملك المستخدم الصلاحية؟ تُستخدم لإخفاء الأزرار والقوائم فقط؛
 * الحماية الحقيقية في الخادم، الذي يرفض أي طلب بلا صلاحية مهما أظهرت الواجهة.
 */
export function can(user: UserProfile | null | undefined, permission: string): boolean {
  return !!user && user.permissions.includes(permission);
}
