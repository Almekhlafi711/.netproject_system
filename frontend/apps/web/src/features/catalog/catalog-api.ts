import {
  getCatalogDiscounts, getCatalogPriceLists, getCatalogPriceListsById, getCatalogProducts, getCatalogProductsCategories,
  getCatalogProductsStats, postCatalogDiscounts, putCatalogDiscountsByIdActive, putCatalogPriceListsByIdMinPrices,
  type CategorySummary, type CreateDiscountRuleCommand, type DiscountRuleResponse, type DiscountTarget as GeneratedDiscountTarget,
  type MinPriceInput, type PriceListDetailResponse, type PriceListLineResponse, type PriceListResponse, type ProductResponse,
  type ProductStats as GeneratedProductStats,
} from "@smartrep/api-client";
import { fmtMoney } from "../../lib/format";

// الأصناف والأسعار على العميل المولَّد من العقد (F3.11): نقطة تُحذف من الخادم تُسقط فحص الأنواع في الشاشة التي تستخدمها.
// الفئات والأصناف وقوائم الأسعار نسخة قراءة من نظام الشركة (ERP) تُحدَّث بالمزامنة (ADR-0009): فلا دالة هنا لإنشائها أو
// تعديل أسعارها. وما تملكه المنصة (D3.1): الحد الأدنى لسعر كل صنف في القائمة، وقواعد الخصم الكمي. والتكلفة والهامش null لمن
// لا يملك صلاحية الربحية.

export type Product = ProductResponse;
export type Category = CategorySummary;
export type ProductStats = GeneratedProductStats;
export type PriceList = PriceListResponse;
export type PriceLine = PriceListLineResponse;
export type PriceListDetail = PriceListDetailResponse;
export type DiscountTarget = GeneratedDiscountTarget;
export type DiscountRule = DiscountRuleResponse;

export const catalogApi = {
  products: (q: { page: number; pageSize?: number; search?: string; category?: string; active?: boolean }) =>
    getCatalogProducts({ Page: q.page, PageSize: q.pageSize ?? 20, Search: q.search || undefined, Category: q.category || undefined, Active: q.active }),
  allProducts: () => getCatalogProducts({ PageSize: 200, Active: true }),
  categories: () => getCatalogProductsCategories(),
  stats: () => getCatalogProductsStats(),

  priceLists: () => getCatalogPriceLists(),
  priceList: (id: string) => getCatalogPriceListsById(id),
  setMinPrices: (id: string, prices: MinPriceInput[]) => putCatalogPriceListsByIdMinPrices(id, { prices }),

  discounts: () => getCatalogDiscounts(),
  createDiscount: (body: CreateDiscountRuleCommand) => postCatalogDiscounts(body),
  setDiscountActive: (id: string, active: boolean) => putCatalogDiscountsByIdActive(id, { active }),
};

/** تنسيق المبالغ بالريال اليمني بلا كسور (أرقام لاتينية لتتسق مع الجداول). */
export const money = fmtMoney;

/** لون هامش الربح: أحمر دون 5%، برتقالي دون 10%، وأخضر لما فوقها. */
export const marginTone = (margin: number | null | undefined) =>
  margin == null ? "text-faint" : margin < 5 ? "text-danger" : margin < 10 ? "text-warning" : "text-success";

export const todayIso = () => new Date().toISOString().slice(0, 10);
