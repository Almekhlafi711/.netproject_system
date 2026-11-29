import { api } from "../../lib/api";

// أنواع إدارة المستخدمين والأدوار وتوزيع الفرق (مطابقة لوحدة الهوية في الخادم)

export type ScopeLevel = "None" | "Own" | "Team" | "Warehouse" | "Branch" | "Company";

export interface RoleOption { name: string; arabicName: string; defaultScope: ScopeLevel; isCommercial: boolean; permissions: string[] }
export interface UnitOption { id: string; branchId: string | null; code: string; name: string; detail: string | null }
export interface AccessOptions {
  roles: RoleOption[]; branches: UnitOption[]; teams: UnitOption[]; warehouses: UnitOption[]; conflictingPairs: [string, string][];
}

export interface UserRow {
  id: string; userName: string; fullName: string; email: string | null; phoneNumber: string | null; roles: string[]; scopeLevel: ScopeLevel;
  branchId: string | null; teamId: string | null; warehouseId: string | null; isActive: boolean; isLockedOut: boolean; mustChangePassword: boolean;
  lastLoginAtUtc: string | null;
}

export interface Role { id: string; name: string; arabicName: string; isSystem: boolean; permissions: string[]; usersCount: number }
export interface PermissionDef { code: string; module: string; arabicName: string }

export interface Device {
  id: string; deviceId: string; deviceName: string | null; platform: string; isApproved: boolean; isBlocked: boolean; firstSeenUtc: string; lastSeenUtc: string;
}

export interface AccessInput { roles: string[]; scopeLevel: ScopeLevel; branchId: string | null; teamId: string | null; warehouseId: string | null }

interface Page<T> { items: T[]; totalCount: number; page: number; pageSize: number }

export const identityApi = {
  users: (q: { page: number; pageSize: number; search?: string; role?: string; isActive?: boolean }) => {
    const p = new URLSearchParams({ page: String(q.page), pageSize: String(q.pageSize) });
    if (q.search) p.set("search", q.search);
    if (q.role) p.set("role", q.role);
    if (q.isActive !== undefined) p.set("isActive", String(q.isActive));
    return api.get<Page<UserRow>>(`/api/v1/identity/users?${p}`);
  },
  options: () => api.get<AccessOptions>("/api/v1/identity/access-options"),
  roles: () => api.get<Role[]>("/api/v1/identity/roles"),
  catalog: () => api.get<PermissionDef[]>("/api/v1/identity/permissions"),
  create: (body: AccessInput & { userName: string; fullName: string; email: string | null; phoneNumber: string | null; temporaryPassword: string }) =>
    api.post<string>("/api/v1/identity/users", body),
  updateAccess: (id: string, body: AccessInput) => api.put<void>(`/api/v1/identity/users/${id}/access`, body),
  setActive: (id: string, isActive: boolean) => api.put<void>(`/api/v1/identity/users/${id}/active`, { isActive }),
  resetPassword: (id: string, temporaryPassword: string) => api.post<void>(`/api/v1/identity/users/${id}/reset-password`, { temporaryPassword }),
  devices: (id: string) => api.get<Device[]>(`/api/v1/identity/users/${id}/devices`),
  setDevice: (id: string, deviceId: string, isApproved: boolean, isBlocked: boolean) =>
    api.put<void>(`/api/v1/identity/users/${id}/devices/${deviceId}`, { isApproved, isBlocked }),
  setRolePermissions: (roleId: string, permissions: string[]) => api.put<void>(`/api/v1/identity/roles/${roleId}/permissions`, { permissions }),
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
