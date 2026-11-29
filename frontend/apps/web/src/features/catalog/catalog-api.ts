import { api } from "../../lib/api";
import { fmtMoney } from "../../lib/format";

// أنواع واجهة المنتجات والأسعار (مطابقة لـ ProductFeatures/PriceListFeatures/DiscountFeatures في الخادم)

export interface Product {
  id: string;
  code: string;
  name: string;
  barcode: string | null;
  category: string;
  brand: string | null;
  unit: string;
  packSize: number;
  standardCost: number;
  taxRate: number;
  isActive: boolean;
  defaultPrice: number | null;
  marginPercent: number | null;
}

export interface ProductInput {
  code?: string;
  name: string;
  barcode?: string | null;
  category: string;
  brand?: string | null;
  unit: string;
  packSize: number;
  standardCost: number;
  taxRate: number;
}

export interface Category { name: string; count: number }

export interface ProductStats { total: number; active: number; categories: number; averageMargin: number | null; lowMargin: number }

export interface PriceList {
  id: string;
  code: string;
  name: string;
  currency: string;
  validFrom: string;
  validTo: string | null;
  isDefault: boolean;
  isActive: boolean;
  isCurrent: boolean;
  linesCount: number;
  averageMargin: number | null;
}

export interface PriceLine {
  productId: string;
  productCode: string;
  productName: string;
  category: string;
  unit: string;
  standardCost: number;
  price: number;
  minPrice: number;
  marginPercent: number | null;
  belowCost: boolean;
}

export interface PriceListDetail { header: PriceList; lines: PriceLine[] }

export type DiscountTarget = "AllProducts" | "Category" | "Product";

export interface DiscountRule {
  id: string;
  name: string;
  target: DiscountTarget;
  category: string | null;
  productId: string | null;
  productName: string | null;
  minQuantity: number;
  discountPercent: number;
  validFrom: string;
  validTo: string | null;
  isActive: boolean;
  isCurrent: boolean;
}

interface Page<T> { items: T[]; totalCount: number }

const qs = (params: Record<string, string | number | boolean | undefined | null>) =>
  Object.entries(params)
    .filter(([, v]) => v !== undefined && v !== null && v !== "")
    .map(([k, v]) => `${k}=${encodeURIComponent(String(v))}`)
    .join("&");

export const catalogApi = {
  products: (q: { page: number; pageSize?: number; search?: string; category?: string; active?: boolean }) =>
    api.get<Page<Product>>(`/api/v1/catalog/products?${qs({ pageSize: 20, ...q })}`),
  allProducts: () => api.get<Page<Product>>(`/api/v1/catalog/products?pageSize=200&active=true`),
  categories: () => api.get<Category[]>("/api/v1/catalog/products/categories"),
  stats: () => api.get<ProductStats>("/api/v1/catalog/products/stats"),
  createProduct: (body: ProductInput) => api.post<string>("/api/v1/catalog/products", body),
  updateProduct: (id: string, body: ProductInput) => api.put<void>(`/api/v1/catalog/products/${id}`, body),
  setProductActive: (id: string, active: boolean) => api.put<void>(`/api/v1/catalog/products/${id}/active`, { active }),

  priceLists: () => api.get<PriceList[]>("/api/v1/catalog/price-lists"),
  priceList: (id: string) => api.get<PriceListDetail>(`/api/v1/catalog/price-lists/${id}`),
  createPriceList: (body: { code: string; name: string; currency: string; validFrom: string; validTo?: string | null; copyFromId?: string | null; adjustPercent: number }) =>
    api.post<string>("/api/v1/catalog/price-lists", body),
  savePrices: (id: string, prices: { productId: string; price: number; minPrice: number }[]) =>
    api.put<void>(`/api/v1/catalog/price-lists/${id}/prices`, { prices }),
  setDefault: (id: string) => api.post<void>(`/api/v1/catalog/price-lists/${id}/default`),
  setPriceListActive: (id: string, active: boolean) => api.put<void>(`/api/v1/catalog/price-lists/${id}/active`, { active }),

  discounts: () => api.get<DiscountRule[]>("/api/v1/catalog/discounts"),
  createDiscount: (body: { name: string; target: DiscountTarget; category?: string | null; productId?: string | null; minQuantity: number; discountPercent: number; validFrom: string; validTo?: string | null }) =>
    api.post<string>("/api/v1/catalog/discounts", body),
  setDiscountActive: (id: string, active: boolean) => api.put<void>(`/api/v1/catalog/discounts/${id}/active`, { active }),
};

/** تنسيق المبالغ بالريال اليمني بلا كسور (أرقام لاتينية لتتسق مع الجداول). */
export const money = fmtMoney;

/** لون هامش الربح: أحمر دون 5%، برتقالي دون 10%، وأخضر لما فوقها. */
export const marginTone = (margin: number | null) =>
  margin === null ? "text-faint" : margin < 5 ? "text-danger" : margin < 10 ? "text-warning" : "text-success";

export const todayIso = () => new Date().toISOString().slice(0, 10);
