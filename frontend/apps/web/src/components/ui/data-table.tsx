import { useMemo, useState, type KeyboardEvent, type MouseEvent, type ReactNode } from "react";
import { ChevronLeft, ChevronRight, Columns3, Download, Search } from "lucide-react";
import { Skeleton } from "./motion";
import { useDismiss } from "./popover";

/**
 * جدول القوائم الموحد: ترقيم من الخادم، فلاتر الشاشة في شريطه، ترتيب بالضغط على رأس العمود، اختيار الأعمدة الظاهرة
 * (يُحفظ لكل جدول)، تصدير CSV، وحالات تحميل وخطأ وفراغ. النقر على صف (أو Enter) يفتح السجل.
 * على الهاتف تتحول الصفوف إلى بطاقات: العمود الأول عنوانها والبقية «عنوان: قيمة».
 * كل قوائم النظام تستخدمه، فتتشابه شاشاتها ويتعلمها المستخدم مرة واحدة.
 */
export interface Column<T> {
  key: string;
  header: string;
  render: (row: T) => ReactNode;
  className?: string;
  /** قيمة الترتيب والتصدير. إن غابت فالعمود لا يُرتَّب ويُصدَّر نصه الظاهر فارغاً. */
  value?: (row: T) => string | number | null | undefined;
  /** عمود مخفي افتراضياً (يمكن إظهاره من «الأعمدة»). */
  hidden?: boolean;
  /** أعمدة الإجراءات لا تُصدَّر ولا تظهر في قائمة الأعمدة. */
  isAction?: boolean;
  /** false: لا يظهر في بطاقة الهاتف (تفصيل ثانوي يكفي في الجدول). */
  mobile?: boolean;
}

export interface DataTableProps<T> {
  columns: Column<T>[];
  rows: T[] | undefined;
  rowKey: (row: T) => string;
  total?: number;
  page: number;
  pageSize: number;
  onPageChange: (page: number) => void;
  isLoading?: boolean;
  error?: string | null;
  onRowOpen?: (row: T) => void;
  emptyText?: string;
  /** اسم ملف التصدير بلا امتداد، ومفتاح حفظ اختيار الأعمدة إن لم يُحدَّد storageKey. */
  exportName?: string;
  storageKey?: string;
  /** فلاتر الشاشة (بحث الخادم، الحالة، الفترة) تُعرض في شريط الجدول نفسه. */
  filters?: ReactNode;
  /** البحث السريع في الصفحة المعروضة؛ يُعطَّل حين تملك الشاشة بحثاً في الخادم ضمن filters. */
  quickSearch?: boolean;
  /** يخفي شريط الأدوات كاملاً (مثل الجداول المضمّنة الصغيرة). */
  hideTools?: boolean;
}

function toCsv<T>(columns: Column<T>[], rows: T[]): string {
  const cols = columns.filter((c) => !c.isAction && c.value);
  const escape = (v: unknown) => `"${String(v ?? "").replaceAll('"', '""')}"`;
  const lines = [cols.map((c) => escape(c.header)).join(",")];
  for (const row of rows) lines.push(cols.map((c) => escape(c.value!(row))).join(","));
  // BOM لكي يعرض Excel النص العربي بترميز UTF-8 صحيح
  return "﻿" + lines.join("\r\n");
}

const storageId = (key: string) => `sr.table.${key}.hidden`;

function readHidden<T>(key: string | undefined, columns: Column<T>[]): Set<string> {
  const defaults = new Set(columns.filter((c) => c.hidden).map((c) => c.key));
  if (!key) return defaults;
  try {
    const saved = JSON.parse(localStorage.getItem(storageId(key)) ?? "null") as string[] | null;
    if (!Array.isArray(saved)) return defaults;
    const known = new Set(columns.map((c) => c.key));
    return new Set(saved.filter((k) => known.has(k)));
  } catch {
    return defaults;
  }
}

/** نقرة على زر أو رابط أو حقل داخل الصف تخصه هو، لا تفتح السجل. */
const fromControl = (e: MouseEvent | KeyboardEvent) =>
  (e.target as HTMLElement).closest("button, a, input, select, textarea, label, [role=button], [role=checkbox]") !== e.currentTarget
  && !!(e.target as HTMLElement).closest("button, a, input, select, textarea, label, [role=button], [role=checkbox]");

export function DataTable<T>({
  columns, rows, rowKey, total = 0, page, pageSize, onPageChange, isLoading, error, onRowOpen,
  emptyText = "لا توجد سجلات.", exportName = "export", storageKey, filters, quickSearch = true, hideTools,
}: DataTableProps<T>) {
  const persistKey = storageKey ?? (exportName !== "export" ? exportName : undefined);
  const [quick, setQuick] = useState("");
  const [sort, setSort] = useState<{ key: string; dir: 1 | -1 } | null>(null);
  const [hiddenKeys, setHiddenKeys] = useState<Set<string>>(() => readHidden(persistKey, columns));
  const [columnsOpen, setColumnsOpen] = useState(false);
  const menuRef = useDismiss<HTMLDivElement>(columnsOpen, () => setColumnsOpen(false));

  const visibleColumns = columns.filter((c) => !hiddenKeys.has(c.key));
  const dataColumns = visibleColumns.filter((c) => !c.isAction);
  const actionColumns = visibleColumns.filter((c) => c.isAction);
  const pages = Math.max(1, Math.ceil(total / pageSize));

  const toggleColumn = (key: string) =>
    setHiddenKeys((cur) => {
      const next = new Set(cur);
      if (!next.delete(key)) next.add(key);
      if (persistKey) {
        try {
          localStorage.setItem(storageId(persistKey), JSON.stringify([...next]));
        } catch {
          // التخزين غير متاح (تصفح خاص): يبقى الاختيار للجلسة فقط
        }
      }
      return next;
    });

  // البحث السريع والترتيب يعملان على الصفحة المعروضة؛ البحث الشامل عبر الخادم من فلاتر الشاشة
  const shown = useMemo(() => {
    let result = rows ?? [];
    const term = quick.trim();
    if (term) {
      const searchable = columns.filter((c) => c.value);
      result = result.filter((r) => searchable.some((c) => String(c.value!(r) ?? "").includes(term)));
    }
    const sortCol = sort && columns.find((c) => c.key === sort.key);
    if (sort && sortCol?.value) {
      const get = sortCol.value;
      result = [...result].sort((a, b) => {
        const x = get(a) ?? "";
        const y = get(b) ?? "";
        return (typeof x === "number" && typeof y === "number" ? x - y : String(x).localeCompare(String(y), "ar")) * sort.dir;
      });
    }
    return result;
  }, [rows, quick, sort, columns]);

  const exportCsv = () => {
    const url = URL.createObjectURL(new Blob([toCsv(columns, shown)], { type: "text/csv;charset=utf-8" }));
    const a = Object.assign(document.createElement("a"), { href: url, download: `${exportName}.csv` });
    a.click();
    URL.revokeObjectURL(url);
  };

  const toggleSort = (c: Column<T>) => {
    if (!c.value) return;
    setSort((cur) => (cur?.key !== c.key ? { key: c.key, dir: 1 } : cur.dir === 1 ? { key: c.key, dir: -1 } : null));
  };

  const open = onRowOpen
    ? {
        role: "button" as const,
        tabIndex: 0,
        onClick: (row: T) => (e: MouseEvent) => !fromControl(e) && onRowOpen(row),
        onKeyDown: (row: T) => (e: KeyboardEvent) => {
          if ((e.key === "Enter" || e.key === " ") && !fromControl(e)) {
            e.preventDefault();
            onRowOpen(row);
          }
        },
      }
    : null;

  const empty = !isLoading && !error && shown.length === 0;

  return (
    <div className="overflow-hidden rounded-xl bg-surface shadow-card ring-1 ring-line">
      {!hideTools && (
        <div className="flex flex-wrap items-center gap-2 border-b border-line px-4 py-3">
          {filters && <div className="flex min-w-0 flex-1 flex-wrap items-center gap-2">{filters}</div>}
          {quickSearch && (
            <div className={`relative min-w-48 ${filters ? "" : "flex-1"} sm:max-w-xs`}>
              <Search className="pointer-events-none absolute start-2.5 top-1/2 size-3.5 -translate-y-1/2 text-faint" aria-hidden />
              <input
                value={quick}
                onChange={(e) => setQuick(e.target.value)}
                placeholder="بحث في الصفحة…"
                aria-label="بحث في الصفحة"
                className="h-[34px] w-full rounded-lg border border-line-strong bg-surface pe-3 ps-8 text-sm outline-none placeholder:text-faint focus:border-primary focus:ring-[3px] focus:ring-primary/15"
              />
            </div>
          )}
          <div className="ms-auto flex items-center gap-1">
            {/* على الهاتف لا أعمدة (بطاقات)، فلا معنى لاختيارها */}
            <div className="relative hidden sm:block" ref={menuRef}>
              <button type="button" onClick={() => setColumnsOpen((v) => !v)} aria-expanded={columnsOpen}
                className="inline-flex h-[30px] items-center gap-1.5 rounded-md px-2.5 text-[13px] text-muted hover:bg-surface-alt hover:text-fg">
                <Columns3 className="size-3.5" /> الأعمدة
              </button>
              {columnsOpen && (
                <div className="animate-scale-in absolute end-0 z-20 mt-1 w-52 space-y-0.5 rounded-lg bg-surface p-1.5 shadow-pop ring-1 ring-line">
                  {columns.filter((c) => !c.isAction).map((c) => (
                    <label key={c.key} className="flex cursor-pointer items-center gap-2 rounded px-2 py-1.5 text-sm hover:bg-surface-alt">
                      <input type="checkbox" checked={!hiddenKeys.has(c.key)} onChange={() => toggleColumn(c.key)} className="accent-primary" />
                      {c.header}
                    </label>
                  ))}
                </div>
              )}
            </div>
            <button type="button" onClick={exportCsv} className="inline-flex h-[30px] items-center gap-1.5 rounded-md px-2.5 text-[13px] text-muted hover:bg-surface-alt hover:text-fg">
              <Download className="size-3.5" /> تصدير
            </button>
          </div>
        </div>
      )}

      {/* الجدول من عرض الجهاز اللوحي فما فوق */}
      <div className="hidden overflow-x-auto sm:block">
        <table className="w-full text-[13px]">
          <thead className="border-b border-line bg-surface-alt/70 text-xs text-muted">
            <tr>
              {visibleColumns.map((c) => (
                <th key={c.key} scope="col" aria-sort={sort?.key === c.key ? (sort.dir === 1 ? "ascending" : "descending") : undefined} className={`whitespace-nowrap px-3.5 py-2.5 text-start font-semibold ${c.className ?? ""}`}>
                  {c.value ? (
                    <button type="button" onClick={() => toggleSort(c)} className="inline-flex items-center gap-1 hover:text-fg">
                      {c.header}
                      <span className="text-xs text-faint">{sort?.key === c.key ? (sort.dir === 1 ? "▲" : "▼") : "⇅"}</span>
                    </button>
                  ) : (
                    c.header
                  )}
                </th>
              ))}
              {open && <th className="w-8" aria-hidden />}
            </tr>
          </thead>
          <tbody className="divide-y divide-line">
            {/* هيكل متلألئ بدل «جارٍ التحميل» فلا تقفز الصفحة عند وصول البيانات */}
            {isLoading && Array.from({ length: 6 }, (_, i) => (
              <tr key={`sk-${i}`} aria-hidden>
                {visibleColumns.map((c, j) => (
                  <td key={c.key} className="px-3.5 py-3">
                    <Skeleton className="h-3.5" style={{ width: `${45 + ((i * 7 + j * 13) % 45)}%` }} />
                  </td>
                ))}
                {open && <td />}
              </tr>
            ))}
            {error && <tr><td colSpan={visibleColumns.length + 1} className="px-4 py-10 text-center text-danger" role="alert">{error}</td></tr>}
            {empty && <tr><td colSpan={visibleColumns.length + 1} className="px-4 py-10 text-center text-faint">{emptyText}</td></tr>}
            {shown.map((row) => (
              <tr
                key={rowKey(row)}
                role={open?.role}
                tabIndex={open?.tabIndex}
                onClick={open?.onClick(row)}
                onKeyDown={open?.onKeyDown(row)}
                className={`group transition-colors hover:bg-surface-alt ${open ? "cursor-pointer outline-none focus-visible:bg-primary-soft" : ""}`}
              >
                {visibleColumns.map((c) => (
                  <td key={c.key} className={`px-3.5 py-2.5 ${c.className ?? ""}`}>{c.render(row)}</td>
                ))}
                {open && (
                  <td className="w-8 pe-3 text-faint">
                    <ChevronLeft className="size-4 opacity-0 transition-opacity group-hover:opacity-100 group-focus-visible:opacity-100" aria-hidden />
                  </td>
                )}
              </tr>
            ))}
          </tbody>
        </table>
      </div>

      {/* الهاتف: بطاقة لكل سجل بدل جدول يُمرَّر أفقياً */}
      <ul className="divide-y divide-line sm:hidden">
        {isLoading && Array.from({ length: 4 }, (_, i) => (
          <li key={`msk-${i}`} className="space-y-2 px-4 py-3" aria-hidden>
            <Skeleton className="h-4 w-2/3" />
            <Skeleton className="h-3 w-1/2" />
          </li>
        ))}
        {error && <li className="px-4 py-10 text-center text-danger" role="alert">{error}</li>}
        {empty && <li className="px-4 py-10 text-center text-faint">{emptyText}</li>}
        {shown.map((row) => {
          const [title, ...rest] = dataColumns.filter((c) => c.mobile !== false);
          return (
            <li
              key={rowKey(row)}
              role={open?.role}
              tabIndex={open?.tabIndex}
              onClick={open?.onClick(row)}
              onKeyDown={open?.onKeyDown(row)}
              className={`px-4 py-3 ${open ? "cursor-pointer outline-none active:bg-surface-alt focus-visible:bg-primary-soft" : ""}`}
            >
              <div className="flex items-start justify-between gap-3">
                <div className="min-w-0 text-sm font-semibold text-fg">{title?.render(row)}</div>
                {open && <ChevronLeft className="mt-0.5 size-4 shrink-0 text-faint" aria-hidden />}
              </div>
              {rest.length > 0 && (
                <dl className="mt-2 grid grid-cols-2 gap-x-4 gap-y-1.5 text-[13px]">
                  {rest.map((c) => (
                    <div key={c.key} className="min-w-0">
                      <dt className="text-[11px] text-faint">{c.header}</dt>
                      <dd className="min-w-0 truncate">{c.render(row)}</dd>
                    </div>
                  ))}
                </dl>
              )}
              {actionColumns.length > 0 && <div className="mt-2 flex flex-wrap justify-end gap-2">{actionColumns.map((c) => <span key={c.key}>{c.render(row)}</span>)}</div>}
            </li>
          );
        })}
      </ul>

      <div className="flex items-center justify-between border-t border-line px-4 py-2.5 text-[13px] text-muted">
        <span className="tabular-nums">{total} سجل</span>
        {pages > 1 && (
          <div className="flex items-center gap-1">
            <button type="button" disabled={page <= 1} onClick={() => onPageChange(page - 1)} aria-label="السابق" className="grid size-[30px] place-items-center rounded hover:bg-surface-alt disabled:opacity-40"><ChevronRight className="size-4" /></button>
            <span className="min-w-12 text-center tabular-nums">{page} / {pages}</span>
            <button type="button" disabled={page >= pages} onClick={() => onPageChange(page + 1)} aria-label="التالي" className="grid size-[30px] place-items-center rounded hover:bg-surface-alt disabled:opacity-40"><ChevronLeft className="size-4" /></button>
          </div>
        )}
      </div>
    </div>
  );
}
