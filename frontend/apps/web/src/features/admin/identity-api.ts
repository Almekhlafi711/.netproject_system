import {
  getIdentityAccessOptions, getIdentityPermissionGrants, getIdentityPermissions, getIdentityRoles, getIdentitySignInEvents, getIdentityUsers,
  getIdentityUsersByIdDevices, getIdentityUsersByIdPermissions, postIdentityPermissionGrantsByIdRevoke, postIdentityUsers,
  postIdentityUsersByIdPermissionGrants, postIdentityUsersByIdResetPassword, putIdentityUsersByIdAccess, putIdentityUsersByIdActive,
  putIdentityUsersByIdDevicesByDeviceId,
  type AccessOptions as AccessOptionsDto, type DeviceResponse, type GetIdentitySignInEventsParams, type PagedResultOfPermissionGrantItem,
  type PagedResultOfSignInEventItem, type PagedResultOfUserListItem, type PermissionDefinition, type PermissionGrantItem, type RoleOption as RoleOptionDto,
  type RoleResponse, type SignInEventItem, type UnitOption as UnitOptionDto, type UserListItem, type UserPermissionsResponse,
} from "@smartrep/api-client";
import { api } from "../../lib/api";

// أنواع إدارة المستخدمين والأدوار: من العميل المولَّد من العقد (F0.6)، فحقل يُحذف أو نقطة تُحذف في الخادم تُسقط فحص
// الأنواع في الشاشة التي تستخدمها (F1.12). يُضيَّق هنا ما يصفه العقد نصاً وهو قائمة محددة (مستوى النطاق).

export type ScopeLevel = "None" | "Own" | "Team" | "Warehouse" | "Branch" | "Company";

export type RoleOption = Omit<RoleOptionDto, "defaultScope"> & { defaultScope: ScopeLevel };
export type UnitOption = UnitOptionDto;
export type AccessOptions = Omit<AccessOptionsDto, "roles" | "conflictingPairs"> & { roles: RoleOption[]; conflictingPairs: [string, string][] };
export type UserRow = Omit<UserListItem, "scopeLevel"> & { scopeLevel: ScopeLevel };
export type Role = RoleResponse;
export type PermissionDef = PermissionDefinition;
export type Device = DeviceResponse;
export type { PermissionGrantItem, SignInEventItem, UserPermissionsResponse };

export interface AccessInput { roles: string[]; scopeLevel: ScopeLevel; branchId: string | null; teamId: string | null; warehouseId: string | null }

export type GrantStatus = "Active" | "Expired" | "Revoked";
export type SignInOutcome = "Succeeded" | "InvalidPassword" | "UnknownUser" | "LockedOut" | "AccountDisabled" | "DeviceBlocked" | "DevicePendingApproval";

export const identityApi = {
  users: (q: { page: number; pageSize: number; search?: string; role?: string; isActive?: boolean }) =>
    getIdentityUsers({ Page: q.page, PageSize: q.pageSize, Search: q.search || undefined, Role: q.role, IsActive: q.isActive }) as Promise<
      Omit<PagedResultOfUserListItem, "items"> & { items: UserRow[] }>,
  options: () => getIdentityAccessOptions() as Promise<AccessOptions>,
  roles: () => getIdentityRoles(),
  catalog: () => getIdentityPermissions(),
  create: (body: AccessInput & { userName: string; fullName: string; email: string | null; phoneNumber: string | null; temporaryPassword: string }) =>
    postIdentityUsers(body),
  updateAccess: (id: string, body: AccessInput) => putIdentityUsersByIdAccess(id, body),
  setActive: (id: string, isActive: boolean) => putIdentityUsersByIdActive(id, { isActive }),
  resetPassword: (id: string, temporaryPassword: string) => postIdentityUsersByIdResetPassword(id, { temporaryPassword }),
  devices: (id: string) => getIdentityUsersByIdDevices(id),
  setDevice: (id: string, deviceId: string, isApproved: boolean, isBlocked: boolean) =>
    putIdentityUsersByIdDevicesByDeviceId(id, deviceId, { isApproved, isBlocked }),

  // ---------- الصلاحيات الإضافية (ADR-0006) ----------
  userPermissions: (id: string) => getIdentityUsersByIdPermissions(id),
  grant: (id: string, body: { permission: string; reason: string; expiresAtUtc: string | null }) => postIdentityUsersByIdPermissionGrants(id, body),
  grants: (q: { page: number; pageSize: number; userId?: string; status?: GrantStatus }): Promise<PagedResultOfPermissionGrantItem> =>
    getIdentityPermissionGrants({ Page: q.page, PageSize: q.pageSize, UserId: q.userId, Status: q.status }),
  revoke: (grantId: string, reason: string) => postIdentityPermissionGrantsByIdRevoke(grantId, { reason }),

  // ---------- سجل الدخول (F1.5) ----------
  signInEvents: (q: { page: number; pageSize: number; search?: string; outcome?: SignInOutcome; fromUtc?: string; toUtc?: string }): Promise<PagedResultOfSignInEventItem> => {
    const params: GetIdentitySignInEventsParams = {
      Page: q.page, PageSize: q.pageSize, Search: q.search || undefined, Outcome: q.outcome, FromUtc: q.fromUtc, ToUtc: q.toUtc,
    };
    return getIdentitySignInEvents(params);
  },
};

/** حالة الصلاحية الإضافية كما يعيدها الخادم (Active / Expired / Revoked). */
export const grantStatusInfo: Record<GrantStatus, { label: string; tone: "green" | "slate" | "red" }> = {
  Active: { label: "سارية", tone: "green" },
  Expired: { label: "منتهية", tone: "slate" },
  Revoked: { label: "مسحوبة", tone: "red" },
};

/** نتائج محاولة الدخول السبع (F1.5). */
export const signInOutcomeInfo: Record<SignInOutcome, { label: string; tone: "green" | "amber" | "red" | "slate" | "blue" }> = {
  Succeeded: { label: "دخول ناجح", tone: "green" },
  InvalidPassword: { label: "كلمة مرور خاطئة", tone: "amber" },
  UnknownUser: { label: "اسم غير موجود", tone: "amber" },
  LockedOut: { label: "حساب مقفل", tone: "red" },
  AccountDisabled: { label: "حساب موقوف", tone: "red" },
  DeviceBlocked: { label: "جهاز محظور", tone: "red" },
  DevicePendingApproval: { label: "جهاز بانتظار الاعتماد", tone: "blue" },
};

// ---------- توزيع الفرق ----------

export interface StaffMember { id: string; name: string; customers: number; lastLoginAtUtc: string | null }
export interface StaffTeam { id: string; code: string; name: string; territoryName: string | null; supervisor: StaffMember | null; reps: StaffMember[]; customers: number }
export interface StaffSupervisor { id: string; name: string; teamId: string | null; teamName: string | null }
export interface StaffingBoard {
  branchId: string; branchName: string; teams: StaffTeam[]; unassignedReps: StaffMember[]; supervisors: StaffSupervisor[]; warnings: string[];
}
export interface StaffingChange { id: string; userName: string; kind: "Rep" | "Supervisor"; fromTeam: string | null; toTeam: string | null; changedByName: string; reason: string | null; atUtc: string }

export const staffingApi = {
  board: (branchId?: string) => api.get<StaffingBoard>(`/api/v1/staffing/board${branchId ? `?branchId=${branchId}` : ""}`),
  history: (branchId?: string) => api.get<StaffingChange[]>(`/api/v1/staffing/history${branchId ? `?branchId=${branchId}` : ""}`),
  moveRep: (repId: string, teamId: string | null, reason?: string) => api.put<void>(`/api/v1/staffing/reps/${repId}/team`, { teamId, reason }),
  setSupervisor: (teamId: string, supervisorId: string | null, reason?: string) =>
    api.put<void>(`/api/v1/staffing/teams/${teamId}/supervisor`, { supervisorId, reason }),
};

// ---------- عرض ----------

export const scopeInfo: Record<ScopeLevel, { label: string; hint: string; needs: ("branch" | "team" | "warehouse")[] }> = {
  Own: { label: "بياناته فقط", hint: "عملاؤه ومستنداته ورحلاته", needs: ["branch", "team"] },
  Team: { label: "فريقه", hint: "مناديب فريقه وعملاؤهم", needs: ["branch", "team"] },
  Warehouse: { label: "مستودعه", hint: "حركات مستودعه وسياراته", needs: ["branch", "warehouse"] },
  Branch: { label: "فرعه", hint: "كل فرق الفرع ومناديبه", needs: ["branch"] },
  Company: { label: "الشركة", hint: "كل الفروع", needs: [] },
  None: { label: "إداري (بلا بيانات تجارية)", hint: "إدارة النظام فقط (BR-03)", needs: [] },
};

const scopeRank: Record<ScopeLevel, number> = { None: 0, Own: 1, Warehouse: 2, Team: 3, Branch: 4, Company: 5 };

/** النطاق الافتراضي لمجموعة أدوار: أعلى نطاق بين أدواره (الجدول 3-1). */
export const defaultScopeOf = (roles: string[], options: RoleOption[]): ScopeLevel =>
  roles.map((r) => options.find((o) => o.name === r)?.defaultScope ?? "Own").sort((a, b) => scopeRank[b] - scopeRank[a])[0] ?? "Own";

export const moduleNames: Record<string, string> = {
  org: "الهيكل التنظيمي والفرق",
  identity: "المستخدمون والأدوار",
  catalog: "المنتجات والأسعار",
  customers: "العملاء",
  planning: "التخطيط والأهداف",
  field: "التتبع الميداني",
  inventory: "المخزون",
  sales: "المبيعات والتحصيل",
  governance: "الاعتمادات والحوكمة",
  profitability: "الربحية",
  notify: "المراسلات",
  archive: "الأرشيف",
  integration: "التكامل",
};

/** صلاحيات لم تُبنَ شاشاتها بعد (دورات لاحقة): تظهر معلَّمة كي لا يُظن أنها تعمل. */

/** ترتيب الأدوار حسب الهرم التنظيمي (من الميدان إلى الإدارة)، ثم الأدوار الإدارية والتقنية. */
const roleOrder = ["SalesRep", "FieldSupervisor", "SalesManager", "FinanceManager", "GeneralManager", "WarehouseKeeper", "SystemAdmin", "ItAdmin"];
export const byHierarchy = (a: { name: string }, b: { name: string }) => (roleOrder.indexOf(a.name) + 1 || 99) - (roleOrder.indexOf(b.name) + 1 || 99);

export const roleTone: Record<string, "green" | "blue" | "violet" | "amber" | "red" | "slate"> = {
  SalesRep: "green", FieldSupervisor: "blue", SalesManager: "violet", FinanceManager: "amber", GeneralManager: "red",
  WarehouseKeeper: "slate", SystemAdmin: "slate", ItAdmin: "slate",
};

/** كلمة مرور مؤقتة قوية سهلة الإملاء (لا أحرف ملتبسة). */
export function temporaryPassword(): string {
  const chars = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789";
  const bytes = crypto.getRandomValues(new Uint8Array(10));
  return `Sr-${Array.from(bytes, (b) => chars[b % chars.length]).join("")}!`;
}
