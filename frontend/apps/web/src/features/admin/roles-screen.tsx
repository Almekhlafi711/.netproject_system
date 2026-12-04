import { Fragment, useMemo, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { Check, ChevronDown, Info, Lock, ShieldCheck, Split } from "lucide-react";
import { Card } from "../../components/ui/card";
import { SearchInput } from "../../components/ui/fields";
import { Skeleton } from "../../components/ui/motion";
import { PageHeader } from "../../components/ui/page-header";
import { byHierarchy, identityApi, moduleNames, type PermissionDef } from "./identity-api";

/** صلاحية تجارية؟ (مطابق لـ Permissions.IsCommercial في الخادم: الأدوار الإدارية والتقنية لا تُمنحها، BR-03). */
const isCommercial = (code: string) =>
  !code.startsWith("identity.") && !code.startsWith("integration.")
  && (!code.startsWith("org.") || code === "org.teams.assign" || code === "org.structure.manage")
  && code !== "notify.messages.use" && code !== "governance.audit.read" && code !== "governance.policies.technical";

const adminRoles = new Set(["SystemAdmin", "ItAdmin"]);

/**
 * مصفوفة الأدوار والصلاحيات (FR-35، ADR-0006) للعرض: كل الأدوار أعمدة وكل الصلاحيات صفوف مجمّعة بالوحدة. صلاحيات كل دور
 * ثابتة في الكود ومعتمدة (مراجعة F1.11)، والزرع يطابق القاعدة معها في كل تشغيل، فلا تُعدَّل من الواجهة. وما يحتاجه موظف
 * بعينه فوق دوره يُمنح له «صلاحية إضافية» بسبب ومدة من شاشة المستخدمين، بالقيود نفسها المعروضة هنا.
 */
export function RolesScreen() {
  const roles = useQuery({ queryKey: ["identity", "roles"], queryFn: identityApi.roles });
  const catalog = useQuery({ queryKey: ["identity", "permissions"], queryFn: identityApi.catalog, staleTime: Infinity });
  const options = useQuery({ queryKey: ["identity", "options"], queryFn: identityApi.options, staleTime: 60_000 });

  const [search, setSearch] = useState("");
  const [collapsed, setCollapsed] = useState<Set<string>>(new Set());

  const list = [...(roles.data ?? [])].sort(byHierarchy);
  const names = useMemo(() => new Map((catalog.data ?? []).map((p) => [p.code, p.arabicName])), [catalog.data]);
  const modules = useMemo(() => {
    const term = search.trim();
    const items = (catalog.data ?? []).filter((p) => !term || p.arabicName.includes(term) || p.code.includes(term));
    return Object.entries(Object.groupBy(items, (p) => p.module)) as [string, PermissionDef[]][];
  }, [catalog.data, search]);

  return (
    <section className="space-y-4">
      <PageHeader title="الأدوار والصلاحيات" breadcrumb={["إدارة النظام", "الأدوار والصلاحيات"]} icon={<ShieldCheck className="size-5" />}
        subtitle="صلاحيات كل دور ثابتة ومعتمدة، تطابقها القاعدة في كل تشغيل للخادم. وما يحتاجه موظف بعينه فوق دوره يُمنح له «صلاحية إضافية» بسبب ومدة من شاشة المستخدمين." />

      <p className="flex items-start gap-2 rounded-lg bg-info-soft p-3 text-sm text-info">
        <Info className="mt-0.5 size-4 shrink-0" />
        <span>للعرض فقط: لا تُعدَّل صلاحيات الأدوار من الواجهة، فلا يتغير «من يرى ماذا» لكل موظفي الدور بنقرة. التغيير يمر بمراجعة
          المصفوفة واعتمادها.</span>
      </p>

      <Card padded={false}>
        <div className="flex flex-wrap items-center gap-3 border-b border-line p-3">
          <div className="w-full sm:w-72"><SearchInput value={search} onChange={setSearch} placeholder="ابحث في الصلاحيات…" /></div>
          <span className="flex items-center gap-1.5 text-xs text-muted"><Lock className="size-3.5" />ممنوعة على أدوار الإدارة (BR-03)</span>
        </div>
        {roles.isPending || catalog.isPending ? (
          <div className="space-y-2 p-4">{Array.from({ length: 8 }, (_, i) => <Skeleton key={i} className="h-8" />)}</div>
        ) : (
          <div className="max-h-[70vh] overflow-auto">
            <table className="w-full border-separate border-spacing-0 text-sm">
              <thead className="sticky top-0 z-10 bg-surface">
                <tr>
                  <th className="sticky start-0 z-20 min-w-72 border-b border-line bg-surface p-3 text-start font-semibold">الصلاحية</th>
                  {list.map((r) => (
                    <th key={r.id} className="min-w-24 border-b border-line p-2 text-center align-bottom">
                      <span className="block text-xs font-bold">{r.arabicName}</span>
                      <span className="block text-[10px] font-normal text-faint">{r.permissions.length} صلاحية · {r.usersCount} مستخدم</span>
                    </th>
                  ))}
                </tr>
              </thead>
              <tbody>
                {modules.map(([module, perms]) => (
                  <Fragment key={module}>
                    <tr>
                      <td colSpan={list.length + 1} className="border-b border-line bg-surface-alt/70 p-0">
                        <button className="flex w-full items-center gap-2 px-3 py-2 text-xs font-bold text-muted hover:text-fg"
                          onClick={() => setCollapsed((c) => { const n = new Set(c); if (!n.delete(module)) n.add(module); return n; })}>
                          <ChevronDown className={`size-3.5 transition ${collapsed.has(module) ? "-rotate-90" : ""}`} />
                          {moduleNames[module] ?? module}<span className="font-normal text-faint">({perms.length})</span>
                        </button>
                      </td>
                    </tr>
                    {!collapsed.has(module) && perms.map((p) => (
                      <tr key={p.code} className="hover:bg-surface-alt/40">
                        <td className="sticky start-0 border-b border-line bg-surface p-2.5 ps-8">
                          <span className="block">{p.arabicName}</span>
                          <span className="whitespace-nowrap font-mono text-[11px] text-faint" dir="ltr">{p.code}</span>
                        </td>
                        {list.map((r) => (
                          <td key={r.id} className="border-b border-line text-center">
                            {r.permissions.includes(p.code)
                              ? <Check className="mx-auto size-4 text-primary" aria-label={`${r.arabicName}: ${p.arabicName}`} />
                              : adminRoles.has(r.name) && isCommercial(p.code)
                                ? <Lock className="mx-auto size-3.5 text-faint/50" aria-label="ممنوعة (BR-03)" />
                                : null}
                          </td>
                        ))}
                      </tr>
                    ))}
                  </Fragment>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </Card>

      <Card>
        <h3 className="flex items-center gap-2 font-bold"><Split className="size-4 text-danger" />صلاحيات لا تجتمع لموظف واحد (فصل المهام)</h3>
        <p className="mt-1 text-sm text-muted">لا يجمعها دور، ولا تُمنح إحداها إضافياً لمن يملك الأخرى (FR-35، BR-02).</p>
        <ul className="mt-3 space-y-2 text-sm">
          {(options.data?.conflictingPairs ?? []).map(([a, b]) => (
            <li key={a + b} className="flex flex-wrap items-center gap-x-2 gap-y-1 rounded-lg bg-surface-alt p-2.5">
              <b>{names.get(a) ?? a}</b><span className="text-faint">لا تجتمع مع</span><b>{names.get(b) ?? b}</b>
            </li>
          ))}
        </ul>
      </Card>
    </section>
  );
}
