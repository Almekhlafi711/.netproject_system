import type { ReactNode } from "react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import * as client from "@smartrep/api-client";
import { setSession } from "../../lib/api";
import { Customer360Screen } from "./customer-360";
import { customersApi, type CustomerDetail } from "./customers-api";

vi.mock("../../lib/auth", () => ({ useAuth: () => ({ user: { id: "m", permissions: ["customers.customers.read", "customers.customers.manage"] } }) }));

const wrap = (ui: ReactNode) => {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(<QueryClientProvider client={queryClient}>{ui}</QueryClientProvider>);
};

const hourAgo = new Date(Date.now() - 3_600_000).toISOString();
const customer = (over: Partial<CustomerDetail>): CustomerDetail => ({
  id: "c1", code: "C-00001", name: "بقالة الوفاء", legalName: null, segment: "Retail", status: "Active", statusReason: null, branchId: "b1",
  branchName: "فرع صنعاء", territoryId: null, territoryName: null, contactPerson: null, phone: "771234500", city: "صنعاء", address: null,
  latitude: null, longitude: null, geofenceMeters: null, taxNumber: null, commercialRegister: null, notes: null, creditLimit: 250_000,
  paymentTermDays: 7, priceListId: null, priceListName: null, currentRepId: null, currentRepName: null, sourceProspectId: null,
  createdAtUtc: hourAgo, modifiedAtUtc: null, assignments: [], sourceSystem: "crm", syncedAtUtc: hourAgo, creditHold: false,
  creditHoldReason: null, creditHoldAtUtc: null, customerSince: null, origin: "BulkLoad", ...over,
});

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
 * F3.11: العميل نسخة قراءة من مجال العملاء في نظام الشركة (ADR-0009، F3.6)، والعملاء على العميل المولَّد من العقد: لا إنشاء ولا
 * تعديل للبيانات التجارية أو الحد أو الحالة، وما تملكه المنصة الملف الميداني (D3.5) وإيقاف الآجل الميداني (D3.2).
 */
describe("العملاء على العقد النهائي", () => {
  it("الكتابة على العميل في العقد والواجهة: الملف الميداني وإيقاف الآجل فقط", () => {
    const writes = Object.keys(client).filter((n) => /^(post|put|delete|patch)CrmCustomers/.test(n)).sort();

    expect(writes).toEqual(["putCrmCustomersByIdCreditHold", "putCrmCustomersByIdFieldProfile"]);
    for (const removed of ["create", "update", "credit", "setStatus"]) expect(customersApi).not.toHaveProperty(removed);
  });

  it("الملف الميداني وإيقاف الآجل يُرسلان إلى نقطتيهما", async () => {
    const fetchMock = stubFetch();

    await customersApi.fieldProfile("c1", { segment: "Kiosk", territoryId: null, contactPerson: "علي", latitude: 15.3, longitude: 44.2, geofenceMeters: null, notes: null });
    await customersApi.creditHold("c1", true, "شيك مرتجع");

    expect(sent(fetchMock)).toEqual([
      { call: "PUT /api/v1/crm/customers/c1/field-profile", body: { segment: "Kiosk", territoryId: null, contactPerson: "علي", latitude: 15.3, longitude: 44.2, geofenceMeters: null, notes: null } },
      { call: "PUT /api/v1/crm/customers/c1/credit-hold", body: { hold: true, reason: "شيك مرتجع" } },
    ]);
  });

  it("ملف العميل يعرض المصدر وإيقاف الآجل بسببه، ويرفعه، بلا تعديل للحد أو الحالة", async () => {
    vi.spyOn(customersApi, "detail").mockResolvedValue(customer({ creditHold: true, creditHoldReason: "شيك مرتجع", creditHoldAtUtc: hourAgo }));
    const fetchMock = stubFetch();

    wrap(<Customer360Screen params={{ id: "c1" }} />);

    expect(await screen.findByText("بقالة الوفاء")).toBeTruthy();
    expect(screen.getByText("crm")).toBeTruthy();
    expect(screen.getByText("الآجل موقوف")).toBeTruthy();
    expect(screen.getByText(/شيك مرتجع/)).toBeTruthy();
    for (const label of [/الشروط الائتمانية/, /إعادة التفعيل/, /^إيقاف$/, /^تعديل$/]) expect(screen.queryByRole("button", { name: label })).toBeNull();
    expect(screen.getByRole("button", { name: /الملف الميداني/ })).toBeTruthy();

    fireEvent.click(screen.getByRole("button", { name: /رفع إيقاف الآجل/ }));

    await waitFor(() => expect(fetchMock).toHaveBeenCalled());
    expect(sent(fetchMock)).toEqual([{ call: "PUT /api/v1/crm/customers/c1/credit-hold", body: { hold: false, reason: null } }]);
  });

  // F3.14: «عميل منذ» بدء التعامل مع الشركة لا وصول السجل إلى المنصة؛ عميل التحميل الأول بلا تاريخ موثوق يبقى «غير معروف»
  it("ملف العميل يعرض بدء التعامل ومصدره، وغير المعروف لا يُملأ بتاريخ الوصول", async () => {
    const detail = vi.spyOn(customersApi, "detail").mockResolvedValue(customer({}));
    const view = wrap(<Customer360Screen params={{ id: "c1" }} />);

    expect(await screen.findByText("عميل منذ")).toBeTruthy();
    expect(screen.getByText("غير معروف")).toBeTruthy();
    expect(screen.getByText("التحميل الأول من الـ ERP")).toBeTruthy();
    view.unmount();

    detail.mockResolvedValue(customer({ customerSince: "2026-12-03", origin: "Platform", sourceProspectId: "p1" }));
    wrap(<Customer360Screen params={{ id: "c1" }} />);

    expect(await screen.findByText("فُتح في المنصة")).toBeTruthy();
    expect(screen.getByText(/٣ ديسمبر ٢٠٢٦|3 ديسمبر 2026/)).toBeTruthy();
    expect(screen.queryByText("غير معروف")).toBeNull();
  });

  it("العميل الموقوف في نظام الشركة يظهر بسببه دون زر لإعادة تفعيله", async () => {
    vi.spyOn(customersApi, "detail").mockResolvedValue(customer({ status: "Suspended", statusReason: "موقوف في نظام الشركة" }));

    wrap(<Customer360Screen params={{ id: "c1" }} />);

    expect(await screen.findByText("موقوف في نظام الشركة", { selector: "span" })).toBeTruthy();
    expect(screen.getByRole("button", { name: /إيقاف الآجل/ })).toBeTruthy();
    expect(screen.queryByRole("button", { name: /إعادة التفعيل/ })).toBeNull();
  });
});
