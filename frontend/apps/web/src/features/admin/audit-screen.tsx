import { useState } from "react";
import { ListScreen } from "../../components/ui/list-screen";
import { Badge, TextInput } from "../../components/ui/fields";
import { LOCALE } from "../../lib/format";

// سجل التدقيق (FR-37، UC-28): كل تغيير بمنفّذه ووقته وقيمه قبل وبعد، للقراءة فقط. والتابع يظهر بجذره (سطر السعر
// ضمن قائمته، F3.12)، وما وصل بالمزامنة منفّذه system:erp-sync.

interface AuditRow {
  id: string;
  timestampUtc: string;
  userName: string | null;
  action: string;
  module: string;
  entityType: string;
  entityId: string;
  rootEntityType: string | null;
  rootEntityId: string | null;
  changedColumns: string | null;
  newValues: string | null;
  oldValues: string | null;
}

const actionNames: Record<string, string> = { Insert: "إضافة", Update: "تعديل", Delete: "حذف", SoftDelete: "إيقاف/حذف منطقي", BulkDelete: "حذف جماعي" };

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
        {
          key: "entity",
          header: "الكيان",
          value: (a) => `${a.module}.${a.entityType}`,
          render: (a) => (
            <span className="whitespace-nowrap font-mono text-xs" dir="ltr">
              {a.module}.{a.entityType}
              {a.rootEntityType && a.rootEntityType !== a.entityType && <span className="block text-muted">⊂ {a.rootEntityType}</span>}
            </span>
          ),
        },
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
