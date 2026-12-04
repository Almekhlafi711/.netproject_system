import type { ReactNode } from "react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import type { UserProfile } from "@smartrep/shared";
import { identityApi, type PermissionGrantItem, type Role, type SignInEventItem, type UserPermissionsResponse } from "./identity-api";
import { RolesScreen } from "./roles-screen";
import { UserPermissionsPanel } from "./permission-grants";
import { SignInEventsScreen } from "./sign-in-events-screen";

let me: Partial<UserProfile> | null = null;
vi.mock("../../lib/auth", () => ({ useAuth: () => ({ user: me }) }));

const wrap = (ui: ReactNode) => {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(<QueryClientProvider client={client}>{ui}</QueryClientProvider>);
};

const catalog = [
  { code: "sales.invoices.create", arabicName: "إنشاء فاتورة", module: "sales" },
  { code: "sales.returns.create", arabicName: "إنشاء مرتجع", module: "sales" },
  { code: "sales.creditnotes.issue", arabicName: "إصدار إشعار دائن", module: "sales" },
  { code: "identity.users.read", arabicName: "عرض المستخدمين", module: "identity" },
];

beforeEach(() => {
  me = { id: "gm", permissions: ["identity.users.read", "identity.permissions.grant"] };
  vi.spyOn(identityApi, "catalog").mockResolvedValue(catalog);
});
afterEach(() => vi.restoreAllMocks());

describe("الأدوار والصلاحيات (للعرض فقط، F1.12)", () => {
  beforeEach(() => {
    const roles: Role[] = [
      { id: "r1", name: "SalesRep", arabicName: "مندوب المبيعات", permissions: ["sales.invoices.create"], usersCount: 4 },
      { id: "r2", name: "SystemAdmin", arabicName: "مسؤول النظام", permissions: ["identity.users.read"], usersCount: 1 },
    ] as Role[];
    vi.spyOn(identityApi, "roles").mockResolvedValue(roles);
    vi.spyOn(identityApi, "options").mockResolvedValue({
      roles: [], branches: [], teams: [], warehouses: [], conflictingPairs: [["sales.invoices.create", "sales.creditnotes.issue"]],
    } as unknown as Awaited<ReturnType<typeof identityApi.options>>);
  });

  it("تعرض المصفوفة بلا خانات تعديل ولا حفظ، وتشرح لماذا", async () => {
    wrap(<RolesScreen />);

    expect(await screen.findByLabelText("مندوب المبيعات: إنشاء فاتورة")).toBeTruthy();
    expect(screen.queryAllByRole("checkbox")).toEqual([]);
    expect(screen.queryByRole("button", { name: /حفظ/ })).toBeNull();
    expect(screen.getByText(/للعرض فقط/)).toBeTruthy();
  });

  it("تُعلِّم ما يُمنع على أدوار الإدارة (BR-03)، وتسرد الأزواج المتعارضة بأسمائها", async () => {
    wrap(<RolesScreen />);

    await screen.findByLabelText("مندوب المبيعات: إنشاء فاتورة");
    // مسؤول النظام × ثلاث صلاحيات مبيعات تجارية
    expect(screen.getAllByLabelText("ممنوعة (BR-03)")).toHaveLength(3);
    const pair = (await screen.findByText("إصدار إشعار دائن", { selector: "b" })).closest("li")!;
    expect(within(pair).getByText("إنشاء فاتورة")).toBeTruthy();
  });
});

describe("صلاحيات الموظف في لوحته (ADR-0006)", () => {
  const grant = (over: Partial<PermissionGrantItem>): PermissionGrantItem => ({
    id: "g1", userId: "u1", userName: "rep1", fullName: "أحمد", permission: "sales.returns.create", permissionName: "إنشاء مرتجع",
    reason: "يغطي زميله", grantedById: "gm", grantedByName: "المدير العام", grantedAtUtc: "2026-12-01T08:00:00Z", expiresAtUtc: null,
    endedAtUtc: null, revokedByName: null, revokeReason: null, status: "Active", ...over,
  } as PermissionGrantItem);

  const permissions = (over: Partial<UserPermissionsResponse> = {}): UserPermissionsResponse => ({
    userId: "u1", fullName: "أحمد", isActive: true, basic: ["sales.invoices.create"], additional: [], effective: ["sales.invoices.create"],
    grantable: ["sales.returns.create"], ...over,
  } as UserPermissionsResponse);

  it("المنح يرسل الصلاحية المختارة وسببه، ولا يُفعَّل قبل سبب كافٍ", async () => {
    vi.spyOn(identityApi, "userPermissions").mockResolvedValue(permissions());
    const granted = vi.spyOn(identityApi, "grant").mockResolvedValue(undefined as never);
    wrap(<UserPermissionsPanel userId="u1" isMe={false} />);

    fireEvent.click(await screen.findByRole("button", { name: "منح صلاحية" }));
    const dialog = screen.getByRole("dialog");
    fireEvent.change(within(dialog).getByRole("combobox"), { target: { value: "sales.returns.create" } });
    const submit = within(dialog).getByRole("button", { name: "منح" }) as HTMLButtonElement;
    const reason = within(dialog).getByPlaceholderText(/يغطي مدير الفرع/);
    fireEvent.change(reason, { target: { value: "قص" } });
    expect(submit.disabled).toBe(true);

    fireEvent.change(reason, { target: { value: "  يغطي زميله في إجازته  " } });
    fireEvent.click(submit);

    await waitFor(() => expect(granted).toHaveBeenCalledWith("u1", { permission: "sales.returns.create", reason: "يغطي زميله في إجازته", expiresAtUtc: null }));
  });

  it("لا يمنح أحد نفسه، ولا يُمنح موظف موقوف، ومن لا يملك المنح لا يرى أزراره", async () => {
    vi.spyOn(identityApi, "userPermissions").mockResolvedValue(permissions({ additional: [grant({})] }));
    const { unmount } = wrap(<UserPermissionsPanel userId="u1" isMe />);
    expect(await screen.findByText(/لا يمنح أحد نفسه/)).toBeTruthy();
    expect(screen.queryByRole("button", { name: "منح صلاحية" })).toBeNull();
    unmount();

    vi.spyOn(identityApi, "userPermissions").mockResolvedValue(permissions({ isActive: false }));
    const second = wrap(<UserPermissionsPanel userId="u1" isMe={false} />);
    await screen.findByText(/لا صلاحيات إضافية/);
    expect(screen.queryByRole("button", { name: "منح صلاحية" })).toBeNull();
    second.unmount();

    me = { id: "admin", permissions: ["identity.users.read"] };
    vi.spyOn(identityApi, "userPermissions").mockResolvedValue(permissions({ additional: [grant({})] }));
    wrap(<UserPermissionsPanel userId="u1" isMe={false} />);
    expect(await screen.findByText("«يغطي زميله»")).toBeTruthy();
    expect(screen.queryByRole("button", { name: "منح صلاحية" })).toBeNull();
    expect(screen.queryByRole("button", { name: "سحب" })).toBeNull();
  });

  it("المسحوبة تُعرض بساحبها وسببها، ولا تُسحب ثانية", async () => {
    vi.spyOn(identityApi, "userPermissions").mockResolvedValue(permissions({
      additional: [grant({ status: "Revoked", revokedByName: "المدير العام", revokeReason: "عاد زميله", endedAtUtc: "2026-12-02T08:00:00Z" })],
    }));
    wrap(<UserPermissionsPanel userId="u1" isMe={false} />);

    expect(await screen.findByText("مسحوبة")).toBeTruthy();
    expect(screen.getByText(/«عاد زميله»/)).toBeTruthy();
    expect(screen.queryByRole("button", { name: "سحب" })).toBeNull();
  });
});

describe("سجل الدخول (F1.5)", () => {
  it("يعرض المحاولة بنتيجتها، والاسم غير الموجود بلا حساب، ويرشّح بالنتيجة من الصفحة الأولى", async () => {
    const event = (over: Partial<SignInEventItem>): SignInEventItem => ({
      id: "e1", atUtc: "2026-12-03T08:00:00Z", userId: "u1", userName: "rep1", fullName: "أحمد", outcome: "Succeeded",
      platform: "web", deviceId: "d1", ipAddress: "10.0.0.5", ...over,
    } as SignInEventItem);
    const fetchEvents = vi.spyOn(identityApi, "signInEvents").mockResolvedValue({
      items: [event({}), event({ id: "e2", userId: null, userName: "ghost", fullName: null, outcome: "UnknownUser", platform: "android" })],
      page: 1, pageSize: 50, totalCount: 2,
    } as Awaited<ReturnType<typeof identityApi.signInEvents>>);
    wrap(<SignInEventsScreen />);

    const table = within(await screen.findByRole("table"));
    expect(await table.findByText("دخول ناجح")).toBeTruthy();
    expect(table.getByText("اسم غير موجود")).toBeTruthy();
    expect(table.getByText("لا حساب بهذا الاسم")).toBeTruthy();

    fireEvent.change(screen.getByLabelText("النتيجة"), { target: { value: "LockedOut" } });
    await waitFor(() => expect(fetchEvents).toHaveBeenLastCalledWith(expect.objectContaining({ page: 1, outcome: "LockedOut" })));
  });

  it("يفتح على آخر 30 يوماً، ومسح «من» يعيد السجل كله (قرار بوابة سبرنت 1)", async () => {
    const fetchEvents = vi.spyOn(identityApi, "signInEvents").mockResolvedValue(
      { items: [], page: 1, pageSize: 50, totalCount: 0 } as Awaited<ReturnType<typeof identityApi.signInEvents>>);
    wrap(<SignInEventsScreen />);

    const since = new Date();
    since.setDate(since.getDate() - 29);
    since.setHours(0, 0, 0, 0);
    await waitFor(() => expect(fetchEvents).toHaveBeenCalled());
    expect(fetchEvents.mock.calls[0]![0]).toMatchObject({ fromUtc: since.toISOString(), toUtc: undefined });

    fireEvent.change(screen.getByLabelText("من يوم"), { target: { value: "" } });
    await waitFor(() => expect(fetchEvents).toHaveBeenLastCalledWith(expect.objectContaining({ page: 1, fromUtc: undefined })));
  });
});
