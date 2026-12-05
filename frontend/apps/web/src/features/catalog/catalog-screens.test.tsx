import type { ReactNode } from "react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import * as client from "@smartrep/api-client";
import { setSession } from "../../lib/api";
import { PriceListsScreen } from "./price-lists-screen";
import { catalogApi, type PriceLine, type PriceList } from "./catalog-api";

const auth = vi.hoisted(() => ({ permissions: [] as string[] }));
vi.mock("../../lib/auth", () => ({
  useAuth: () => ({ user: { id: "m", permissions: auth.permissions } }),
  useCanSeeCost: () => auth.permissions.includes("catalog.cost.read"),
}));

const wrap = (ui: ReactNode) => {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(<QueryClientProvider client={queryClient}>{ui}</QueryClientProvider>);
};

const hourAgo = new Date(Date.now() - 3_600_000).toISOString();
const list: PriceList = {
  id: "l1", code: "WHL", name: "أسعار الجملة", currency: "YER", validFrom: "2026-01-01", validTo: null, isDefault: true, isActive: true,
  isCurrent: true, linesCount: 2, averageMargin: 12, sourceSystem: "sales", syncedAtUtc: hourAgo,
};
const line = (over: Partial<PriceLine>): PriceLine => ({
  productId: "p1", productCode: "P-001", productName: "زيت 1 لتر", category: "زيوت", unit: "كرتون", standardCost: 800, price: 1000,
  minPrice: 900, marginPercent: 20, belowCost: false, ...over,
});

function withList(lines: PriceLine[]) {
  vi.spyOn(catalogApi, "priceLists").mockResolvedValue([list]);
  vi.spyOn(catalogApi, "priceList").mockResolvedValue({ header: list, lines });
}

function stubFetch() {
  const fetchMock = vi.fn().mockImplementation(() => Promise.resolve(new Response(null, { status: 204 })));
  vi.stubGlobal("fetch", fetchMock);
  return fetchMock;
}

const sent = (fetchMock: ReturnType<typeof vi.fn>) =>
  fetchMock.mock.calls.map(([url, init]) => ({ call: `${(init as RequestInit).method} ${url as string}`, body: JSON.parse((init as RequestInit).body as string) as unknown }));

afterEach(() => {
  vi.restoreAllMocks();
  vi.unstubAllGlobals();
  setSession(null);
});

/**
 * F3.11: القوائم وأسعارها نسخة قراءة من نظام الشركة (ADR-0009)، والحد الأدنى وحده ما تملكه المنصة (D3.1). الشاشة على العميل
 * المولَّد من العقد: لا إنشاء قائمة ولا سعر ولا إضافة أصناف، والحد يُحرَّر في سطره أو جماعياً ويُرسل ما تغيّر وحده.
 */
describe("قوائم الأسعار على العقد النهائي", () => {
  it("لا نقطة لإنشاء القوائم أو تعديل أسعارها في العقد، والكتابة الوحيدة الحد الأدنى", () => {
    const writes = Object.keys(client).filter((n) => /^(post|put|delete|patch)CatalogPriceLists/.test(n));

    expect(writes).toEqual(["putCatalogPriceListsByIdMinPrices"]);
  });

  it("تعرض القائمة بمصدرها وسعر البيع للقراءة، ولا إنشاء ولا افتراضية ولا إضافة أصناف", async () => {
    auth.permissions = ["catalog.products.read", "catalog.prices.manage", "catalog.cost.read"];
    withList([line({})]);

    wrap(<PriceListsScreen />);

    expect(await screen.findByText("زيت 1 لتر")).toBeTruthy();
    expect(screen.getByText("sales")).toBeTruthy();
    expect(screen.getByLabelText("الحد الأدنى زيت 1 لتر")).toBeTruthy();
    expect(screen.queryByLabelText(/^سعر /)).toBeNull();
    for (const label of [/قائمة جديدة/, /إضافة أصناف/, /جعلها افتراضية/, /^إيقاف$/, /^تفعيل$/]) expect(screen.queryByRole("button", { name: label })).toBeNull();
  });

  it("حد فوق السعر يُرفض قبل الإرسال، وحد دون التكلفة يُعلَّم، ويُرسل السطر المعدّل وحده", async () => {
    auth.permissions = ["catalog.products.read", "catalog.prices.manage", "catalog.cost.read"];
    withList([line({}), line({ productId: "p2", productCode: "P-002", productName: "سكر 1 كجم", standardCost: 400, price: 500, minPrice: 450 })]);
    const fetchMock = stubFetch();

    wrap(<PriceListsScreen />);
    const min = await screen.findByLabelText("الحد الأدنى زيت 1 لتر");
    const save = () => screen.getByRole("button", { name: /حفظ/ }) as HTMLButtonElement;

    fireEvent.change(min, { target: { value: "1200" } });
    expect(screen.getByRole("alert").textContent).toContain("BR-05");
    expect(save().disabled).toBe(true);

    fireEvent.change(min, { target: { value: "750" } });
    expect(screen.queryByRole("alert")).toBeNull();
    expect(screen.getByText("دون التكلفة")).toBeTruthy();
    fireEvent.click(save());

    await waitFor(() => expect(fetchMock).toHaveBeenCalled());
    expect(sent(fetchMock)).toEqual([{ call: "PUT /api/v1/catalog/price-lists/l1/min-prices", body: { prices: [{ productId: "p1", minPrice: 750 }] } }]);
  });

  it("الضبط الجماعي يجعل الحد نسبة من سعر البيع لكل الأصناف", async () => {
    auth.permissions = ["catalog.products.read", "catalog.prices.manage", "catalog.cost.read"];
    withList([line({}), line({ productId: "p2", productCode: "P-002", productName: "سكر 1 كجم", standardCost: 400, price: 500, minPrice: 450 })]);
    const fetchMock = stubFetch();

    wrap(<PriceListsScreen />);
    await screen.findByText("زيت 1 لتر");
    fireEvent.change(screen.getByLabelText("نسبة الحد الأدنى من السعر"), { target: { value: "85" } });
    fireEvent.click(screen.getByRole("button", { name: "تطبيق على الكل" }));
    fireEvent.click(screen.getByRole("button", { name: /حفظ/ }));

    await waitFor(() => expect(fetchMock).toHaveBeenCalled());
    expect(sent(fetchMock)[0]!.body).toEqual({ prices: [{ productId: "p1", minPrice: 850 }, { productId: "p2", minPrice: 425 }] });
  });

  it("من لا يرى التكلفة لا يرى عمودها ولا الهامش، ومن لا يدير الأسعار يقرأ الحد دون تحريره", async () => {
    auth.permissions = ["catalog.products.read"];
    // F3.13: الخادم لا يرسل حقول التكلفة لمن لا يملك catalog.cost.read، فلا تصل فارغة بل غائبة
    const hidden = line({});
    delete hidden.standardCost;
    delete hidden.marginPercent;
    delete hidden.belowCost;
    withList([hidden]);

    wrap(<PriceListsScreen />);

    expect(await screen.findByText("زيت 1 لتر")).toBeTruthy();
    expect(screen.queryByText("التكلفة")).toBeNull();
    expect(screen.queryByText("الهامش")).toBeNull();
    expect(screen.queryByRole("spinbutton")).toBeNull();
    expect(screen.queryByRole("button", { name: /حفظ/ })).toBeNull();
  });
});
