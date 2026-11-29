import { useState } from "react";
import { useForm } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { z } from "zod";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { ApiError, can, errorMessage, Permissions } from "@smartrep/shared";
import { api } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { DataTable, type Column } from "../../components/ui/data-table";
import { Field, TextInput } from "../../components/ui/fields";
import { PageHeader, StatusPill } from "../../components/ui/page-header";
import { Toolbar, ToolButton } from "../../components/ui/toolbar";
import { confirmAction } from "../../components/ui/confirm";
import { useShortcut, Shortcuts } from "../../workspace/shortcuts";

// ============================================================================
// شاشة الفروع (FR-01) — القالب المرجعي لكل شاشات «قائمة + نموذج»:
//   قائمة مرقّمة بالبحث ← زر «جديد» (F2) ينقل لنموذج ← حفظ (Ctrl+S) ← رجوع للقائمة.
// ============================================================================

interface Branch {
  id: string;
  code: string;
  name: string;
  city: string | null;
  address: string | null;
  phone: string | null;
  isActive: boolean;
}

interface Page<T> {
  items: T[];
  totalCount: number;
}

const PAGE_SIZE = 20;

export function BranchesScreen() {
  const { user } = useAuth();
  const queryClient = useQueryClient();
  const canManage = can(user, Permissions.organization.manage);

  const [mode, setMode] = useState<"list" | "form">("list");
  const [editing, setEditing] = useState<Branch | null>(null);
  const [page, setPage] = useState(1);
  const [search, setSearch] = useState("");
  const [submittedSearch, setSubmittedSearch] = useState("");

  const branches = useQuery({
    queryKey: ["org", "branches", page, submittedSearch],
    queryFn: () =>
      api.get<Page<Branch>>(
        `/api/v1/org/branches?page=${page}&pageSize=${PAGE_SIZE}&search=${encodeURIComponent(submittedSearch)}`,
      ),
    placeholderData: (previous) => previous,
  });

  const deactivate = useMutation({
    mutationFn: (id: string) => api.post(`/api/v1/org/branches/${id}/deactivate`),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ["org", "branches"] }),
  });

  const openNew = () => {
    setEditing(null);
    setMode("form");
  };

  useShortcut(Shortcuts.new, openNew, { enabled: canManage && mode === "list" });

  if (mode === "form") {
    return (
      <BranchForm
        branch={editing}
        onDone={() => {
          setMode("list");
          void queryClient.invalidateQueries({ queryKey: ["org", "branches"] });
        }}
        onCancel={() => setMode("list")}
      />
    );
  }

  const columns: Column<Branch>[] = [
    { key: "code", header: "الرمز", value: (b) => b.code, render: (b) => <span className="font-mono">{b.code}</span> },
    { key: "name", header: "اسم الفرع", value: (b) => b.name, render: (b) => <span className="font-medium">{b.name}</span> },
    { key: "city", header: "المدينة", value: (b) => b.city, render: (b) => b.city ?? "—" },
    { key: "address", header: "العنوان", hidden: true, value: (b) => b.address, render: (b) => b.address ?? "—" },
    { key: "phone", header: "الهاتف", value: (b) => b.phone, render: (b) => <span dir="ltr">{b.phone ?? "—"}</span> },
    {
      key: "status",
      header: "الحالة",
      value: (b) => (b.isActive ? "نشط" : "موقوف"),
      render: (b) => <StatusPill active={b.isActive} inactiveText="موقوف" />,
    },
    {
      key: "actions",
      header: "إجراء",
      isAction: true,
      render: (b) =>
        canManage && (
          <div className="flex gap-1">
            <ToolButton label="تعديل" onClick={() => { setEditing(b); setMode("form"); }} />
            {b.isActive && (
              <ToolButton
                label="إيقاف"
                danger
                onClick={async () => {
                  if (await confirmAction({ title: `إيقاف الفرع «${b.name}»`, message: "لن يُحذف، ويبقى تاريخه وتقاريره متاحة.", confirmLabel: "إيقاف", danger: true })) deactivate.mutate(b.id);
                }}
              />
            )}
          </div>
        ),
    },
  ];

  return (
    <section className="space-y-4">
      <PageHeader
        title="الفروع"
        breadcrumb={["الهيكل التنظيمي", "الفروع"]}
        subtitle={`${branches.data?.totalCount ?? 0} فرع ضمن نطاقك`}
      />

      <Toolbar
        onNew={canManage ? openNew : undefined}
        onSearch={() => document.getElementById("branches-search")?.focus()}
      />

      <form
        onSubmit={(e) => {
          e.preventDefault();
          setPage(1);
          setSubmittedSearch(search);
        }}
      >
        <TextInput
          id="branches-search"
          value={search}
          onChange={(e) => setSearch(e.target.value)}
          placeholder="ابحث بالاسم أو الرمز ثم Enter…"
          aria-label="بحث"
        />
      </form>

      {deactivate.error && (
        <p role="alert" className="rounded-lg bg-danger-soft p-3 text-sm text-danger">{errorMessage(deactivate.error)}</p>
      )}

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
        onRowOpen={canManage ? (b) => { setEditing(b); setMode("form"); } : undefined}
      />
    </section>
  );
}

// ---------------------------------------------------------------------------

const schema = z.object({
  code: z.string().trim().min(1, "رمز الفرع مطلوب").max(20, "الرمز لا يتجاوز 20 حرفاً")
    .regex(/^[A-Za-z0-9-]+$/, "الحروف اللاتينية والأرقام والشرطة فقط"),
  name: z.string().trim().min(1, "اسم الفرع مطلوب").max(150),
  city: z.string().trim().max(100).optional(),
  address: z.string().trim().max(300).optional(),
  phone: z.string().trim().max(30).optional(),
});

type FormValues = z.infer<typeof schema>;

function BranchForm({ branch, onDone, onCancel }: { branch: Branch | null; onDone: () => void; onCancel: () => void }) {
  const isEdit = branch !== null;
  const {
    register, handleSubmit, setError, formState: { errors, isSubmitting },
  } = useForm<FormValues>({
    resolver: zodResolver(schema),
    defaultValues: {
      code: branch?.code ?? "",
      name: branch?.name ?? "",
      city: branch?.city ?? "",
      address: branch?.address ?? "",
      phone: branch?.phone ?? "",
    },
  });
  const [serverError, setServerError] = useState<string | null>(null);

  const save = handleSubmit(async (values) => {
    setServerError(null);
    try {
      if (isEdit) {
        await api.put(`/api/v1/org/branches/${branch.id}`, {
          name: values.name, city: values.city, address: values.address, phone: values.phone,
        });
      } else {
        await api.post("/api/v1/org/branches", values);
      }
      onDone();
    } catch (error) {
      // أخطاء الحقول من الخادم (مثل تكرار الرمز) تظهر بجانب الحقل، وغيرها في أعلى النموذج
      if (error instanceof ApiError && error.problem.errors) {
        for (const field of ["code", "name", "city", "address", "phone"] as const) {
          const message = error.fieldError(field);
          if (message) setError(field, { message });
        }
      }
      setServerError(errorMessage(error));
    }
  });

  useShortcut(Shortcuts.save, () => void save());
  useShortcut(Shortcuts.escape, onCancel);

  return (
    <form onSubmit={save} noValidate className="space-y-4">
      <PageHeader
        title={isEdit ? `تعديل الفرع: ${branch.name}` : "فرع جديد"}
        breadcrumb={["الهيكل التنظيمي", "الفروع", isEdit ? "تعديل" : "جديد"]}
        onBack={onCancel}
        backLabel="العودة للقائمة"
      />

      <Toolbar onSave={() => void save()} isSaving={isSubmitting} extra={<ToolButton label="رجوع" hint="Esc" onClick={onCancel} />} />

      {serverError && <p role="alert" className="rounded-lg bg-danger-soft p-3 text-sm text-danger">{serverError}</p>}

      <div className="grid grid-cols-1 max-w-3xl gap-4 rounded-xl bg-surface p-6 shadow-card ring-1 ring-line sm:grid-cols-2">
        <Field label="رمز الفرع" error={errors.code?.message}>
          <TextInput {...register("code")} dir="ltr" disabled={isEdit} placeholder="B01" autoFocus={!isEdit} />
        </Field>
        <Field label="اسم الفرع" error={errors.name?.message}>
          <TextInput {...register("name")} autoFocus={isEdit} />
        </Field>
        <Field label="المدينة" error={errors.city?.message}>
          <TextInput {...register("city")} />
        </Field>
        <Field label="الهاتف" error={errors.phone?.message}>
          <TextInput {...register("phone")} dir="ltr" />
        </Field>
        <div className="sm:col-span-2">
          <Field label="العنوان" error={errors.address?.message}>
            <TextInput {...register("address")} />
          </Field>
        </div>
      </div>
    </form>
  );
}
