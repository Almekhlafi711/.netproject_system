import { useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { errorMessage } from "@smartrep/shared";
import { api } from "../../lib/api";
import { ListScreen } from "../../components/ui/list-screen";
import { PageHeader } from "../../components/ui/page-header";
import { Badge, TextInput } from "../../components/ui/fields";
import { ToolButton } from "../../components/ui/toolbar";
import { LOCALE } from "../../lib/format";

// ---------------------------------------------------------------------------
// سجل التدقيق
// ---------------------------------------------------------------------------

interface AuditRow {
  id: string;
  timestampUtc: string;
  userName: string | null;
  action: string;
  module: string;
  entityType: string;
  entityId: string;
  changedColumns: string | null;
  newValues: string | null;
  oldValues: string | null;
}

const actionNames: Record<string, string> = { Insert: "إضافة", Update: "تعديل", Delete: "حذف", SoftDelete: "إيقاف/حذف منطقي" };

export function AuditScreen() {
  const [entityType, setEntityType] = useState("");
  const [expanded, setExpanded] = useState<string | null>(null);

  return (
    <ListScreen<AuditRow>
      title="سجل التدقيق"
      description="كل تغيير في بيانات النظام: من فعل ماذا ومتى، وما القيمة قبل التغيير وبعده. للقراءة فقط."
      path="/api/v1/gov/audit-logs"
      queryKey={["gov", "audit"]}
      rowKey={(a) => a.id}
      searchable={false}
      extraQuery={entityType ? `&entityType=${encodeURIComponent(entityType)}` : ""}
      toolbarExtra={
        <TextInput
          value={entityType}
          onChange={(e) => setEntityType(e.target.value)}
          placeholder="نوع الكيان (Branch, AppUser…)"
          dir="ltr"
          className="!w-56"
          aria-label="فلتر نوع الكيان"
        />
      }
      columns={[
        { key: "time", header: "الوقت", value: (a) => a.timestampUtc, render: (a) => new Date(a.timestampUtc).toLocaleString(LOCALE) },
        { key: "user", header: "المنفّذ", value: (a) => a.userName, render: (a) => a.userName ?? "—" },
        { key: "action", header: "العملية", render: (a) => <Badge tone={a.action === "Insert" ? "green" : a.action === "Update" ? "amber" : "red"}>{actionNames[a.action] ?? a.action}</Badge> },
        { key: "entity", header: "الكيان", value: (a) => `${a.module}.${a.entityType}`, render: (a) => <span className="whitespace-nowrap font-mono text-xs" dir="ltr">{a.module}.{a.entityType}</span> },
        {
          key: "changes",
          header: "التفاصيل",
          render: (a) => (
            <div className="max-w-md">
              <button className="text-xs text-primary hover:underline" onClick={() => setExpanded(expanded === a.id ? null : a.id)}>
                {a.changedColumns ?? "عرض القيم"}
              </button>
              {expanded === a.id && (
                <pre dir="ltr" className="mt-2 overflow-auto rounded bg-surface-alt p-2 text-xs">
                  {JSON.stringify({ before: a.oldValues && JSON.parse(a.oldValues), after: a.newValues && JSON.parse(a.newValues) }, null, 2)}
                </pre>
              )}
            </div>
          ),
        },
      ]}
    />
  );
}

// ---------------------------------------------------------------------------
// السياسات القابلة للتهيئة
// ---------------------------------------------------------------------------

interface Policy { key: string; value: string; valueType: string; category: string; description: string; minValue: number | null; maxValue: number | null }

const categoryNames: Record<string, string> = { security: "الأمان", tracking: "التتبع", approval: "الاعتماد", forecast: "التنبؤ" };

export function PoliciesScreen() {
  const queryClient = useQueryClient();
  const policies = useQuery({ queryKey: ["gov", "policies"], queryFn: () => api.get<Policy[]>("/api/v1/gov/policies") });
  const [values, setValues] = useState<Record<string, string>>({});
  const [errors, setErrors] = useState<Record<string, string>>({});

  const save = useMutation({
    mutationFn: ({ key, value }: { key: string; value: string }) => api.put(`/api/v1/gov/policies/${key}`, { value }),
    onSuccess: async (_, { key }) => {
      setErrors((e) => ({ ...e, [key]: "" }));
      setValues(({ [key]: _removed, ...rest }) => rest);
      await queryClient.invalidateQueries({ queryKey: ["gov", "policies"] });
    },
    onError: (error, { key }) => setErrors((e) => ({ ...e, [key]: errorMessage(error) })),
  });

  const grouped = Object.groupBy(policies.data ?? [], (p) => p.category);

  return (
    <section className="space-y-4">
      <PageHeader title="السياسات" breadcrumb={["إدارة النظام", "السياسات"]}
        subtitle="قيم تشغيلية تُضبط بلا أي تعديل برمجي، ولكل قيمة حدود تمنع ضبطها بما يعطّل النظام." />

      {Object.entries(grouped).map(([category, items]) => (
        <div key={category} className="rounded-xl bg-surface p-4 shadow-card ring-1 ring-line">
          <h2 className="mb-3 font-semibold">{categoryNames[category] ?? category}</h2>
          <ul className="divide-y divide-line">
            {items?.map((p) => {
              const current = values[p.key] ?? p.value;
              const changed = current !== p.value;
              return (
                <li key={p.key} className="flex flex-wrap items-center gap-3 py-3">
                  <div className="min-w-64 flex-1">
                    <p className="text-sm">{p.description}</p>
                    <p className="font-mono text-xs text-faint" dir="ltr">
                      {p.key}{p.minValue !== null && ` · ${p.minValue}–${p.maxValue}`}
                    </p>
                    {errors[p.key] && <p role="alert" className="text-xs text-danger">{errors[p.key]}</p>}
                  </div>
                  {p.valueType === "Boolean" ? (
                    <input
                      type="checkbox"
                      checked={current === "true"}
                      onChange={(e) => setValues((v) => ({ ...v, [p.key]: String(e.target.checked) }))}
                      className="size-5 accent-primary"
                      aria-label={p.description}
                    />
                  ) : (
                    <TextInput
                      value={current}
                      onChange={(e) => setValues((v) => ({ ...v, [p.key]: e.target.value }))}
                      dir="ltr"
                      className="!w-28 text-center"
                      aria-label={p.description}
                    />
                  )}
                  <ToolButton label="حفظ" primary disabled={!changed || save.isPending} onClick={() => save.mutate({ key: p.key, value: current })} />
                </li>
              );
            })}
          </ul>
        </div>
      ))}
    </section>
  );
}
