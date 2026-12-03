import { afterEach, describe, expect, it, vi } from "vitest";
import { getOrgBranches, postArchiveRecordsByIdAttachments, postOrgTerritories } from "@smartrep/api-client";
import { ApiError } from "@smartrep/shared";
import { setSession } from "./api";
import { reportNetwork } from "./connection";

const json = (body: unknown, status = 200, type = "application/json") =>
  new Response(JSON.stringify(body), { status, headers: { "Content-Type": type } });

const sent = (fetchMock: ReturnType<typeof vi.fn>) => {
  const [url, init] = fetchMock.mock.calls[0] as [string, RequestInit];
  return { url, init, headers: new Headers(init.headers) };
};

/**
 * F0.6: الدوال المولَّدة من العقد المحفوظ تمر بعميل التطبيق نفسه (lib/api.ts)، لا بـ fetch مباشرة: التوكن واللغة، والرفض
 * ApiError بسببه، وحارس الاتصال، ورفع الملفات.
 */
describe("عميل الـ API المولَّد", () => {
  afterEach(() => {
    reportNetwork(true);
    setSession(null);
    vi.unstubAllGlobals();
  });

  it("يرسل الطلب بالمسار والمعاملات والتوكن، ويعيد الجسم بنوعه", async () => {
    const page = { items: [], page: 2, pageSize: 20, totalCount: 0 };
    const fetchMock = vi.fn().mockResolvedValue(json(page));
    vi.stubGlobal("fetch", fetchMock);
    setSession({ accessToken: "token-1" } as Parameters<typeof setSession>[0]);

    const result = await getOrgBranches({ Page: 2, Search: "عدن" });

    const { url, init, headers } = sent(fetchMock);
    expect(url).toBe("/api/v1/org/branches?Page=2&Search=%D8%B9%D8%AF%D9%86");
    expect(init.method).toBe("GET");
    expect(headers.get("Authorization")).toBe("Bearer token-1");
    expect(headers.get("Accept-Language")).toBe("ar");
    expect(result.totalCount).toBe(0);
  });

  it("الرفض يصل ApiError بسببه العربي ورمزه", async () => {
    vi.stubGlobal("fetch", vi.fn().mockResolvedValue(json(
      { status: 409, title: "تعارض", detail: "رمز المنطقة مستخدم", code: "Territory.DuplicateCode" }, 409, "application/problem+json")));

    const error = await postOrgTerritories({ branchId: "b1", code: "N1", name: "الشمال", description: null }).catch((e: unknown) => e);

    expect(error).toBeInstanceOf(ApiError);
    expect((error as ApiError).problem).toMatchObject({ status: 409, code: "Territory.DuplicateCode", detail: "رمز المنطقة مستخدم" });
  });

  it("الكتابة دون اتصال تُرفض قبل أي طلب، والقراءة تُرسل", async () => {
    const fetchMock = vi.fn().mockResolvedValue(json({ items: [], page: 1, pageSize: 20, totalCount: 0 }));
    vi.stubGlobal("fetch", fetchMock);
    reportNetwork(false);

    const error = await postOrgTerritories({ branchId: "b1", code: "N1", name: "الشمال", description: null }).catch((e: unknown) => e);
    expect((error as ApiError).problem.code).toBe("Connection.Unavailable");
    expect(fetchMock).not.toHaveBeenCalled();

    await getOrgBranches();
    expect(fetchMock).toHaveBeenCalledOnce();
  });

  it("رفع الملفات يرسل FormData ويترك نوعها للمتصفح", async () => {
    const fetchMock = vi.fn().mockResolvedValue(new Response(null, { status: 204 }));
    vi.stubGlobal("fetch", fetchMock);

    await postArchiveRecordsByIdAttachments("r1", { files: [new Blob(["%PDF"], { type: "application/pdf" })] });

    const { url, init, headers } = sent(fetchMock);
    expect(url).toBe("/api/v1/archive/records/r1/attachments");
    expect(init.body).toBeInstanceOf(FormData);
    expect(headers.has("Content-Type")).toBe(false);
  });
});
