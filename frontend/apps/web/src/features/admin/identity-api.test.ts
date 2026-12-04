import { afterEach, describe, expect, it, vi } from "vitest";
import * as client from "@smartrep/api-client";
import { Permissions } from "@smartrep/shared";
import matrix from "../../../../../../docs/security/permission-matrix.md?raw";
import { setSession } from "../../lib/api";
import { identityApi } from "./identity-api";

const ok = (body: unknown = {}) => new Response(JSON.stringify(body), { status: 200, headers: { "Content-Type": "application/json" } });

const call = (fetchMock: ReturnType<typeof vi.fn>) => {
  const [url, init] = fetchMock.mock.calls[0] as [string, RequestInit];
  return { url, method: init.method, body: init.body ? JSON.parse(init.body as string) as unknown : undefined };
};

/**
 * F1.12: شاشات الهوية على العقد النهائي. نقاطها من العميل المولَّد، فنقطة تُحذف من الخادم تُسقط فحص الأنواع؛ وهنا نثبت
 * المسارات الجديدة نفسها، وأن رموز الصلاحيات في الواجهة كلها من المصفوفة المعتمدة (لا رمز محذوف مثل identity.roles.manage).
 */
describe("identityApi على العقد النهائي", () => {
  afterEach(() => {
    setSession(null);
    vi.unstubAllGlobals();
  });

  it("المنح يُرسل إلى صلاحيات الموظف بالسبب والمدة", async () => {
    const fetchMock = vi.fn().mockResolvedValue(ok());
    vi.stubGlobal("fetch", fetchMock);

    await identityApi.grant("u1", { permission: "sales.returns.create", reason: "يغطي زميله", expiresAtUtc: null });

    expect(call(fetchMock)).toEqual({
      url: "/api/v1/identity/users/u1/permission-grants", method: "POST",
      body: { permission: "sales.returns.create", reason: "يغطي زميله", expiresAtUtc: null },
    });
  });

  it("السحب يُرسل إلى المنح نفسه بسببه", async () => {
    const fetchMock = vi.fn().mockResolvedValue(new Response(null, { status: 204 }));
    vi.stubGlobal("fetch", fetchMock);

    await identityApi.revoke("g1", "انتهت الإجازة");

    expect(call(fetchMock)).toEqual({ url: "/api/v1/identity/permission-grants/g1/revoke", method: "POST", body: { reason: "انتهت الإجازة" } });
  });

  it("سجل المنح وسجل الدخول يُرسلان مرشحاتهما، والفارغ لا يُرسل", async () => {
    const fetchMock = vi.fn().mockImplementation(() => Promise.resolve(ok({ items: [], page: 1, pageSize: 20, totalCount: 0 })));
    vi.stubGlobal("fetch", fetchMock);

    await identityApi.grants({ page: 2, pageSize: 20, status: "Revoked" });
    await identityApi.signInEvents({ page: 1, pageSize: 50, search: "", outcome: "LockedOut", fromUtc: "2026-12-01T00:00:00.000Z" });

    const urls = fetchMock.mock.calls.map(([url]) => decodeURIComponent(url as string));
    expect(urls).toEqual([
      "/api/v1/identity/permission-grants?Page=2&PageSize=20&Status=Revoked",
      "/api/v1/identity/sign-in-events?Page=1&PageSize=50&Outcome=LockedOut&FromUtc=2026-12-01T00:00:00.000Z",
    ]);
  });

  it("لا نقطة لتعديل صلاحيات الدور في العقد ولا في الواجهة (ADR-0006)", () => {
    expect(Object.keys(client).filter((name) => /^putIdentityRoles/.test(name))).toEqual([]);
    expect(Object.keys(identityApi)).not.toContain("setRolePermissions");
  });

  it("كل رمز صلاحية في الواجهة موجود في المصفوفة المعتمدة", () => {
    const approved = new Set([...matrix.matchAll(/^\| `([a-z.]+)` \|/gm)].map((m) => m[1]));
    const used = Object.values(Permissions).flatMap((group) => Object.values(group as Record<string, string>));

    expect(approved.size).toBeGreaterThan(50);
    expect(used.filter((code) => !approved.has(code))).toEqual([]);
    expect(used).toContain("identity.permissions.grant");
  });
});
