import { Fragment, useMemo, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { AlertTriangle, ChevronDown, Lock, RotateCcw, Save, ShieldCheck } from "lucide-react";
import { can, errorMessage, Permissions } from "@smartrep/shared";
import { useAuth } from "../../lib/auth";
import { Button } from "../../components/ui/button";
import { Card } from "../../components/ui/card";
import { SearchInput } from "../../components/ui/fields";
import { Skeleton } from "../../components/ui/motion";
import { PageHeader } from "../../components/ui/page-header";
import { toast } from "../../components/ui/toast";
import { byHierarchy, identityApi, moduleNames, type PermissionDef, type Role } from "./identity-api";

/** صلاحية تجارية؟ (مطابق لـ Permissions.IsCommercial في الخادم: الأدوار الإدارية والتقنية لا تُمنحها، BR-03). */
const isCommercial = (code: string) =>
  !code.startsWith("identity.") && !code.startsWith("integration.") && (!code.startsWith("org.") || code === "org.teams.assign")
  && code !== "notify.messages.use" && code !== "governance.audit.read" && code !== "governance.policies.manage";

const adminRoles = new Set(["SystemAdmin", "ItAdmin"]);


/**
 * مصفوفة الأدوار والصلاحيات (FR-35): كل الأدوار أعمدة وكل الصلاحيات صفوف مجمّعة بالوحدة، فيُرى توزيع الصلاحيات
 * على الشركة كلها في شاشة واحدة. القيود تظهر قبل الحفظ: الأدوار الإدارية مقفلة عن الصلاحيات التجارية (BR-03)،
 * والصلاحيات المتعارضة في دور واحد تُبرز (فصل المهام). الحفظ يسري فوراً على كل أعضاء الدور وجلساتهم المفتوحة.
 */
export function RolesScreen() {
  const { user } = useAuth();
  const canEdit = can(user, Permissions.identity.rolesManage);
  const queryClient = useQueryClient();
  const roles = useQuery({ queryKey: ["identity", "roles"], queryFn: identityApi.roles });
  const catalog = useQuery({ queryKey: ["identity", "permissions"], queryFn: identityApi.catalog, staleTime: Infinity });
  const options = useQuery({ queryKey: ["identity", "options"], queryFn: identityApi.options, staleTime: 60_000 });

  const [drafts, setDrafts] = useState<Record<string, Set<string>>>({});
  const [search, setSearch] = useState("");
  const [collapsed, setCollapsed] = useState<Set<string>>(new Set());

  const list = [...(roles.data ?? [])].sort(byHierarchy);
  const current = (r: Role) => drafts[r.id] ?? new Set(r.permissions);
  const changed = list.filter((r) => drafts[r.id] && !sameSet(drafts[r.id]!, r.permissions));
  const conflictPairs = options.data?.conflictingPairs ?? [];

  const toggle = (r: Role, code: string) => {
    if (!canEdit || (adminRoles.has(r.name) && isCommercial(code))) return;
    setDrafts((d) => {
      const next = new Set(d[r.id] ?? r.permissions);
      if (!next.delete(code)) next.add(code);
      return { ...d, [r.id]: next };
    });
  };

  const conflictsOf = (r: Role) => conflictPairs.filter(([a, b]) => current(r).has(a) && current(r).has(b));
  const blocking = changed.flatMap((r) => conflictsOf(r).map((c) => ({ role: r, pair: c })));

  const save = useMutation({
    mutationFn: async () => {
      for (const r of changed) await identityApi.setRolePermissions(r.id, [...drafts[r.id]!]);
    },
    onSuccess: async () => {
      const users = changed.reduce((s, r) => s + r.usersCount, 0);
      toast.success(`حُفظت صلاحيات ${changed.length} دور`, `سرت فوراً على ${users} مستخدم: جلساتهم المفتوحة تجددت بالصلاحيات الجديدة.`);
      setDrafts({});
      await queryClient.invalidateQueries({ queryKey: ["identity"] });
    },
    onError: async (e) => {
      toast.error("تعذر حفظ بعض الأدوار", errorMessage(e));
      await queryClient.invalidateQueries({ queryKey: ["identity", "roles"] });
    },
  });

  const modules = useMemo(() => {
    const term = search.trim();
    const items = (catalog.data ?? []).filter((p) => !term || p.arabicName.includes(term) || p.code.includes(term));
    return Object.entries(Object.groupBy(items, (p) => p.module)) as [string, PermissionDef[]][];
  }, [catalog.data, search]);

  return (
    <section className="space-y-4">
      <PageHeader title="الأدوار والصلاحيات" breadcrumb={["إدارة النظام", "الأدوار والصلاحيات"]} icon={<ShieldCheck className="size-5" />}
        subtitle="منح صلاحية أو سحبها يسري فوراً على كل أعضاء الدور: يُرفض توكنهم القديم في الخادم، وتتجدد جلساتهم المفتوحة فتظهر الشاشات أو تختفي."
        actions={canEdit && changed.length > 0 && (
          <>
            <Button icon={<RotateCcw className="size-4" />} onClick={() => setDrafts({})}>تراجع</Button>
            <Button variant="primary" icon={<Save className="size-4" />} loading={save.isPending} disabled={blocking.length > 0} onClick={() => save.mutate()}>
              حفظ {changed.length} دور ({changed.reduce((s, r) => s + r.usersCount, 0)} مستخدم)
            </Button>
          </>
        )} />

      {!canEdit && <p className="rounded-lg bg-info-soft p-3 text-sm text-info">عرض فقط: تعديل الأدوار يتطلب صلاحية «إدارة الأدوار والصلاحيات».</p>}
      {blocking.map(({ role, pair }) => (
        <p key={role.id + pair.join()} className="flex items-center gap-2 rounded-lg bg-danger-soft p-3 text-sm text-danger">
          <AlertTriangle className="size-4" />دور «{role.arabicName}» يجمع صلاحيتين متعارضتين (فصل المهام): <span className="whitespace-nowrap font-mono" dir="ltr">{pair[0]}</span> و <span className="whitespace-nowrap font-mono" dir="ltr">{pair[1]}</span>
        </p>
      ))}

      <Card padded={false}>
        <div className="flex flex-wrap items-center gap-3 border-b border-line p-3">
          <div className="w-full sm:w-72"><SearchInput value={search} onChange={setSearch} placeholder="ابحث في الصلاحيات…" /></div>
          <span className="flex items-center gap-1.5 text-xs text-muted"><Lock className="size-3.5" />مقفلة لأدوار الإدارة (BR-03)</span>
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
                      <span className={`block text-xs font-bold ${drafts[r.id] && !sameSet(drafts[r.id]!, r.permissions) ? "text-warning" : ""}`}>{r.arabicName}</span>
                      <span className="block text-[10px] font-normal text-faint">{current(r).size} صلاحية · {r.usersCount} مستخدم</span>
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
                          <span className="flex items-center gap-2">
                            {p.arabicName}
                          </span>
                          <span className="whitespace-nowrap font-mono text-[11px] text-faint" dir="ltr">{p.code}</span>
                        </td>
                        {list.map((r) => {
                          const locked = adminRoles.has(r.name) && isCommercial(p.code);
                          const on = current(r).has(p.code);
                          const was = r.permissions.includes(p.code);
                          const conflict = on && conflictsOf(r).some((pair) => pair.includes(p.code));
                          return (
                            <td key={r.id} className={`border-b border-line text-center ${on !== was ? "bg-warning-soft/60" : ""}`}>
                              {locked ? (
                                <Lock className="mx-auto size-3.5 text-faint/50" aria-label="مقفلة (BR-03)" />
                              ) : (
                                <input type="checkbox" checked={on} disabled={!canEdit} onChange={() => toggle(r, p.code)}
                                  aria-label={`${p.arabicName} — ${r.arabicName}`}
                                  className={`size-4 cursor-pointer accent-primary disabled:cursor-default ${conflict ? "outline outline-2 outline-offset-2 outline-danger" : ""}`} />
                              )}
                            </td>
                          );
                        })}
                      </tr>
                    ))}
                  </Fragment>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </Card>
    </section>
  );
}

function sameSet(a: Set<string>, b: string[]) {
  return a.size === b.length && b.every((x) => a.has(x));
}
