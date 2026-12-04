import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { Building2, RefreshCw } from "lucide-react";
import { errorMessage } from "@smartrep/shared";
import { fmtDateTime, fmtRelative } from "../../lib/format";
import { Card } from "../../components/ui/card";
import { Badge, TextInput } from "../../components/ui/fields";
import { Skeleton } from "../../components/ui/motion";
import { DataTable, type Column } from "../../components/ui/data-table";
import { PageHeader, StatusPill } from "../../components/ui/page-header";
import { orgApi, type Branch, type Company } from "./org-api";

// ============================================================================
// الشركة والفروع (FR-01، ADR-0007): نسخة قراءة من نظام الشركة (ERP) تُحدَّث بالمزامنة. لا إنشاء ولا تعديل ولا إيقاف هنا:
// تغييرها في نظام الشركة يصل مع المزامنة التالية، وفرعٌ أوقفه هناك يمنع العمليات الجديدة فيه وتُستكمل المفتوحة.
// ============================================================================

const PAGE_SIZE = 20;

/** مصدر السجل وآخر مزامنة له: «يدوي» لما لم يأتِ من نظام الشركة (بيانات تجريبية قديمة). */
function SyncInfo({ source, syncedAtUtc }: { source: string | null; syncedAtUtc: string | null }) {
  if (!source) return <Badge tone="slate">يدوي</Badge>;
  return (
    <span className="inline-flex items-center gap-1.5 text-sm" title={syncedAtUtc ? fmtDateTime(syncedAtUtc) : undefined}>
      <Badge tone="blue">{source}</Badge>
      <span className="text-muted">{syncedAtUtc ? fmtRelative(syncedAtUtc) : "لم يُزامَن"}</span>
    </span>
  );
}

function CompanyCard({ company }: { company: Company }) {
  return (
    <Card>
      <div className="flex flex-wrap items-start justify-between gap-4">
        <div className="flex items-center gap-3">
          <span className="grid size-11 place-items-center rounded-xl bg-primary-soft text-primary"><Building2 className="size-5" /></span>
          <div>
            <p className="flex items-center gap-2 text-lg font-bold">{company.name}<span className="font-mono text-xs text-faint">{company.code}</span></p>
            <p className="text-sm text-muted">الرقم الضريبي: <span dir="ltr">{company.taxNumber ?? "—"}</span></p>
          </div>
        </div>
        <div className="flex flex-col items-end gap-1.5">
          <StatusPill active={company.isActive} inactiveText="موقوفة" />
          <SyncInfo source={company.sourceSystem} syncedAtUtc={company.syncedAtUtc} />
        </div>
      </div>
    </Card>
  );
}

export function BranchesScreen() {
  const [page, setPage] = useState(1);
  const [search, setSearch] = useState("");
  const [submittedSearch, setSubmittedSearch] = useState("");

  const company = useQuery({ queryKey: ["org", "company"], queryFn: orgApi.company, staleTime: 60_000 });
  const branches = useQuery({
    queryKey: ["org", "branches", page, submittedSearch],
    queryFn: () => orgApi.branches({ page, pageSize: PAGE_SIZE, search: submittedSearch }),
    placeholderData: (previous) => previous,
  });

  const columns: Column<Branch>[] = [
    { key: "code", header: "الرمز", value: (b) => b.code, render: (b) => <span className="font-mono">{b.code}</span> },
    { key: "name", header: "اسم الفرع", value: (b) => b.name, render: (b) => <span className="font-medium">{b.name}</span> },
    { key: "city", header: "المدينة", value: (b) => b.city, render: (b) => b.city ?? "—" },
    { key: "address", header: "العنوان", hidden: true, value: (b) => b.address, render: (b) => b.address ?? "—" },
    { key: "phone", header: "الهاتف", value: (b) => b.phone, render: (b) => <span dir="ltr">{b.phone ?? "—"}</span> },
    { key: "costCenter", header: "مركز التكلفة", value: (b) => b.costCenterCode, render: (b) => <span className="font-mono">{b.costCenterCode ?? "—"}</span> },
    {
      key: "source", header: "المصدر وآخر مزامنة", value: (b) => b.sourceSystem ?? "يدوي",
      render: (b) => <SyncInfo source={b.sourceSystem} syncedAtUtc={b.syncedAtUtc} />,
    },
    {
      key: "status", header: "الحالة", value: (b) => (b.isActive ? "نشط" : "موقوف"),
      render: (b) => <StatusPill active={b.isActive} inactiveText="موقوف" />,
    },
  ];

  return (
    <section className="space-y-4">
      <PageHeader
        title="الشركة والفروع"
        breadcrumb={["الهيكل التنظيمي", "الفروع"]}
        icon={<Building2 className="size-5" />}
        subtitle={(
          <span className="inline-flex items-center gap-1.5">
            <RefreshCw className="size-3.5" />
            نسخة من نظام الشركة تُحدَّث بالمزامنة، فلا تُعدَّل هنا · {branches.data?.totalCount ?? 0} فرع ضمن نطاقك
          </span>
        )}
      />

      {company.isPending ? <Skeleton className="h-24 !rounded-xl" />
        : company.error ? <p role="alert" className="rounded-lg bg-danger-soft p-3 text-sm text-danger">{errorMessage(company.error)}</p>
        : <CompanyCard company={company.data} />}

      <form onSubmit={(e) => { e.preventDefault(); setPage(1); setSubmittedSearch(search); }}>
        <TextInput id="branches-search" value={search} onChange={(e) => setSearch(e.target.value)} placeholder="ابحث بالاسم أو الرمز ثم Enter…" aria-label="بحث" />
      </form>

      <DataTable
        columns={columns}
        rows={branches.data?.items}
        rowKey={(b) => b.id}
        total={branches.data?.totalCount}
        exportName="branches"
        page={page}
        pageSize={PAGE_SIZE}
        onPageChange={setPage}
        isLoading={branches.isPending}
        error={branches.error ? errorMessage(branches.error) : null}
      />
    </section>
  );
}
