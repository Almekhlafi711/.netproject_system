import { afterEach, describe, expect, it, vi } from "vitest";
import { isOffline, probeServer, purgeLegacyOfflineData, reportNetwork } from "./connection";

describe("حالة الاتصال (ADR-0005)", () => {
  afterEach(() => {
    reportNetwork(true);
    vi.unstubAllGlobals();
  });

  it("فشل الوصول للخادم يحجب المنصة، وأول رد منه يرفع الحجبة", () => {
    reportNetwork(false);
    expect(isOffline()).toBe(true);

    reportNetwork(true);
    expect(isOffline()).toBe(false);
  });

  it("أي رد من الخادم نفسه يعني أنه متاح حتى لو كان 401، وأخطاء الشبكة والبوابة تعني الانقطاع", async () => {
    vi.stubGlobal("fetch", vi.fn().mockRejectedValue(new TypeError("Failed to fetch")));
    expect(await probeServer()).toBe(false);
    expect(isOffline()).toBe(true);

    vi.stubGlobal("fetch", vi.fn().mockResolvedValue(new Response(null, { status: 502 })));
    expect(await probeServer()).toBe(false);
    expect(isOffline()).toBe(true);

    vi.stubGlobal("fetch", vi.fn().mockResolvedValue(new Response(null, { status: 401 })));
    expect(await probeServer()).toBe(true);
    expect(isOffline()).toBe(false);
  });

  it("تمحو النسخة المحلية التي حفظتها الإصدارات السابقة، وتُبقي تفضيلات الواجهة", () => {
    localStorage.setItem("smartrep.offline.v1", JSON.stringify({ userId: "u1", state: { queries: [{ data: "بيانات عمل" }] } }));
    localStorage.setItem("smartrep.theme", "dark");

    purgeLegacyOfflineData();

    expect(localStorage.getItem("smartrep.offline.v1")).toBeNull();
    expect(localStorage.getItem("smartrep.theme")).toBe("dark");
  });
});
