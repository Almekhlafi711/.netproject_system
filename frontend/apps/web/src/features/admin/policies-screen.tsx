import { useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { getGovPolicies, putGovPoliciesByKey, type PolicyResponse } from "@smartrep/api-client";
import { can, errorMessage, Permissions } from "@smartrep/shared";
import { useAuth } from "../../lib/auth";
import { PageHeader } from "../../components/ui/page-header";
import { TextInput } from "../../components/ui/fields";
import { ToolButton } from "../../components/ui/toolbar";

// ============================================================================
// السياسات القابلة للتهيئة (FR-40، UC-30) على العميل المولَّد من العقد. لكل فئة صاحبها (القرار D2.2، F2.7): التجارية للمدير
// العام والتقنية للمسؤولَين، والخادم لا يعيد لكلٍّ إلا فئاته ويرفض تعديل غيرها؛ فالشاشة تعرض ما يصلها كما هو.
// ============================================================================

export const policyCategoryNames: Record<string, string> = {
  approval: "الاعتماد",
  field: "الميدان: المصروفات والإغلاق اليومي",
  inventory: "المخزون: تسامح الاستلام ومهلة الإفادة",
  planning: "التخطيط",
  sales: "المبيعات",
  security: "الأمان",
  tracking: "التتبع",
  forecast: "التنبؤ",
};

export const policiesApi = {
  list: () => getGovPolicies(),
  update: (key: string, value: string) => putGovPoliciesByKey(key, { value }),
};

/** ما يضبطه المستخدم، بحسب صلاحيتي الفئتين. */
export function policiesScope(has: (permission: string) => boolean) {
  const business = has(Permissions.governance.policiesBusiness);
  const technical = has(Permissions.governance.policiesTechnical);
  return business && technical ? "السياسات التجارية والتقنية"
    : business ? "السياسات التجارية: حدود الاعتماد، والمصروفات والإغلاق اليومي، والتخطيط، والخصم والمرتجع"
    : "السياسات التقنية: الأمان، والتتبع، والتنبؤ";
}

export function PoliciesScreen() {
  const { user } = useAuth();
  const queryClient = useQueryClient();
  const policies = useQuery({ queryKey: ["gov", "policies"], queryFn: policiesApi.list });
  const [values, setValues] = useState<Record<string, string>>({});
  const [errors, setErrors] = useState<Record<string, string>>({});

  const save = useMutation({
    mutationFn: ({ key, value }: { key: string; value: string }) => policiesApi.update(key, value),
    onSuccess: async (_, { key }) => {
      setErrors((e) => ({ ...e, [key]: "" }));
      setValues(({ [key]: _removed, ...rest }) => rest);
      await queryClient.invalidateQueries({ queryKey: ["gov", "policies"] });
    },
    onError: (error, { key }) => setErrors((e) => ({ ...e, [key]: errorMessage(error) })),
  });

  const grouped = Object.groupBy(policies.data ?? [], (p: PolicyResponse) => p.category);

  return (
    <section className="space-y-4">
      <PageHeader title="السياسات" breadcrumb={["إدارة النظام", "السياسات"]}
        subtitle={`${policiesScope((p) => can(user, p))}. قيم تُضبط بلا أي تعديل برمجي وتسري فوراً، ولكل قيمة حدود تمنع ضبطها بما يعطّل النظام.`} />

      {policies.error && <p role="alert" className="rounded-lg bg-danger-soft p-3 text-sm text-danger">{errorMessage(policies.error)}</p>}

      {Object.entries(grouped).map(([category, items]) => (
        <div key={category} className="rounded-xl bg-surface p-4 shadow-card ring-1 ring-line">
          <h2 className="mb-3 font-semibold">{policyCategoryNames[category] ?? category}</h2>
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
