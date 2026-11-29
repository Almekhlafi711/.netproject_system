import { useState, type ReactNode } from "react";
import { useQuery } from "@tanstack/react-query";
import { errorMessage } from "@smartrep/shared";
import { api } from "../../lib/api";
import { DataTable, type Column } from "./data-table";
import { TextInput } from "./fields";
import { PageHeader } from "./page-header";
import { Toolbar } from "./toolbar";

interface Page<T> {
  items: T[];
  totalCount: number;
}

/**
 * شاشة قائمة للقراءة: عنوان، شريط أدوات، بحث، جدول مرقّم. تكفي لمعظم شاشات الاستعراض
 * (المناطق، الفرق، المستخدمون، سجل التدقيق...) بكتابة تعريف الأعمدة والمسار فقط.
 * `extraQuery`: معاملات إضافية للرابط (فلاتر) مثل &module=org.
 */
export function ListScreen<T>({
  title, description, path, queryKey, columns, rowKey, searchable = true, extraQuery = "", toolbarExtra, pageSize = 20, breadcrumb,
}: {
  title: string;
  description?: string;
  path: string;
  queryKey: readonly unknown[];
  columns: Column<T>[];
  rowKey: (row: T) => string;
  searchable?: boolean;
  extraQuery?: string;
  toolbarExtra?: ReactNode;
  pageSize?: number;
  breadcrumb?: string[];
}) {
  const [page, setPage] = useState(1);
  const [search, setSearch] = useState("");
  const [submitted, setSubmitted] = useState("");

  const query = useQuery({
    queryKey: [...queryKey, page, submitted, extraQuery],
    queryFn: () =>
      api.get<Page<T>>(`${path}?page=${page}&pageSize=${pageSize}&search=${encodeURIComponent(submitted)}${extraQuery}`),
    placeholderData: (previous) => previous,
  });

  return (
    <section className="space-y-4">
      <PageHeader
        title={title}
        breadcrumb={breadcrumb ?? [title]}
        subtitle={`${query.data?.totalCount ?? 0} سجل${description ? ` — ${description}` : ""}`}
      />

      <Toolbar onSearch={searchable ? () => document.getElementById(`search-${path}`)?.focus() : undefined} extra={toolbarExtra} />

      {searchable && (
        <form
          onSubmit={(e) => {
            e.preventDefault();
            setPage(1);
            setSubmitted(search);
          }}
        >
          <TextInput
            id={`search-${path}`}
            value={search}
            onChange={(e) => setSearch(e.target.value)}
            placeholder="ابحث ثم Enter…"
            aria-label="بحث"
          />
        </form>
      )}

      <DataTable
        columns={columns}
        rows={query.data?.items}
        rowKey={rowKey}
        total={query.data?.totalCount}
        page={page}
        pageSize={pageSize}
        exportName={path.split("/").pop()}
        onPageChange={setPage}
        isLoading={query.isPending}
        error={query.error ? errorMessage(query.error) : null}
      />
    </section>
  );
}
