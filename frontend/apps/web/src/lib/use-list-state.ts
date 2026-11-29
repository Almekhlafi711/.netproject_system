import { useState } from "react";

type FilterValues = Record<string, string | boolean>;

/** القيمة الأولى false تُستنتج نوعاً حرفياً؛ الفلتر المنطقي يقبل القيمتين. */
type Widen<F> = { [K in keyof F]: F[K] extends boolean ? boolean : F[K] };

/**
 * حالة شاشة قائمة في مكان واحد: الصفحة، نص البحث المكتوب والمرسل للخادم، والفلاتر. أي تغيير في فلتر أو بحث يعيد إلى
 * الصفحة الأولى (لا يبقى المستخدم في صفحة 7 من نتائج لم تعد موجودة). تُغني عن أربع أو خمس حالات تُكتب في كل شاشة.
 */
export function useListState<I extends FilterValues>(initial: I, pageSize = 20) {
  type F = Widen<I>;
  const [page, setPage] = useState(1);
  const [filters, setFilters] = useState<F>(initial as F);
  const [search, setSearchText] = useState("");
  const [query, setQuery] = useState("");

  const set = <K extends keyof F>(key: K, value: F[K]) => {
    setFilters((f) => ({ ...f, [key]: value }));
    setPage(1);
  };

  /** ما كُتب في البحث؛ مسح الحقل يعيد كل النتائج فوراً دون Enter. */
  const setSearch = (value: string) => {
    setSearchText(value);
    if (!value.trim() && query) {
      setQuery("");
      setPage(1);
    }
  };

  const submit = () => {
    setQuery(search.trim());
    setPage(1);
  };

  /** يعيد فلاتر محددة (أو كلها) إلى قيمها الأولى. */
  const reset = (keys?: (keyof F)[]) => {
    setFilters((f) => (keys ? keys.reduce((acc, k) => ({ ...acc, [k]: (initial as F)[k] }), f) : (initial as F)));
    setPage(1);
  };

  /** عدد الفلاتر المغيّرة من بين المفاتيح المعطاة (لشارة زر «فلاتر»). */
  const activeCount = (keys: (keyof F)[]) => keys.filter((k) => filters[k] !== (initial as F)[k]).length;

  return { page, setPage, pageSize, filters, set, search, setSearch, query, submit, reset, activeCount };
}

export type ListState<I extends FilterValues> = ReturnType<typeof useListState<I>>;
