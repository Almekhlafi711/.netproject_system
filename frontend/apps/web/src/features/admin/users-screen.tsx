import { useEffect, useMemo, useState } from "react";
import { useAction } from "../../lib/use-action";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { AlertTriangle, Ban, CheckCircle2, Copy, KeyRound, Laptop, Lock, Plus, ShieldCheck, ShieldPlus, Smartphone, UserPlus, Users } from "lucide-react";
import { can, errorMessage, Permissions } from "@smartrep/shared";
import { useAuth } from "../../lib/auth";
import { fmtDateTime, fmtRelative } from "../../lib/format";
import { FormModal } from "../../components/ui/form-modal";
import { Button } from "../../components/ui/button";
import { StatCard } from "../../components/ui/card";
import { DataTable, type Column } from "../../components/ui/data-table";
import { Badge, Field, SearchInput, SelectInput, TextInput } from "../../components/ui/fields";
import { FilterChips } from "../../components/ui/filter-chips";
import { Segmented } from "../../components/ui/segmented";
import { Drawer, Tabs } from "../../components/ui/overlay";
import { PageHeader } from "../../components/ui/page-header";
import { stagger } from "../../components/ui/motion";
import { confirmAction } from "../../components/ui/confirm";
import { UserPermissionsPanel } from "./permission-grants";
import {
  byHierarchy, defaultScopeOf, identityApi, moduleNames, roleTone, scopeInfo, temporaryPassword,
  type AccessInput, type AccessOptions, type ScopeLevel, type UserRow,
} from "./identity-api";

const PAGE_SIZE = 20;

/**
 * إدارة المستخدمين (UC-03، FR-34..36) على طريقة Salesforce Setup: قائمة بالفلاتر، ولوحة جانبية لكل مستخدم
 * تعدّل أدواره ونطاق بياناته وتعرض صلاحياته الفعلية قبل الحفظ، وإعادة تعيين كلمة المرور، والأجهزة.
 * كل تغيير يسري فوراً: الخادم يُبطل توكنات المستخدم ويرسل لمتصفحه المفتوح إشارة تجديد الجلسة.
 */
export function UsersScreen() {
  const { user: me } = useAuth();
  const canManage = can(me, Permissions.identity.usersManage);
  const queryClient = useQueryClient();
  const [page, setPage] = useState(1);
  const [search, setSearch] = useState("");
  const [role, setRole] = useState("");
  const [status, setStatus] = useState<"" | "active" | "inactive">("");
  const [selected, setSelected] = useState<UserRow | null>(null);
  const [creating, setCreating] = useState(false);

  const options = useQuery({ queryKey: ["identity", "options"], queryFn: identityApi.options, staleTime: 60_000 });
  const users = useQuery({
    queryKey: ["identity", "users", page, search, role, status],
    queryFn: () => identityApi.users({ page, pageSize: PAGE_SIZE, search, role: role || undefined, isActive: status === "" ? undefined : status === "active" }),
    placeholderData: (p) => p,
  });
  const all = useQuery({ queryKey: ["identity", "users", "all"], queryFn: () => identityApi.users({ page: 1, pageSize: 200 }) });

  const o = options.data;
  const names = useMemo(() => unitNames(o), [o]);
  const roleName = (r: string) => o?.roles.find((x) => x.name === r)?.arabicName ?? r;
  const refresh = () => void queryClient.invalidateQueries({ queryKey: ["identity"] });

  const stats = useMemo(() => {
    const list = all.data?.items ?? [];
    return {
      total: all.data?.totalCount ?? 0,
      active: list.filter((u) => u.isActive).length,
      locked: list.filter((u) => u.isLockedOut).length,
      pendingPassword: list.filter((u) => u.mustChangePassword).length,
      byRole: Object.entries(Object.groupBy(list.flatMap((u) => u.roles), (r) => r)).map(([r, v]) => ({ role: r, count: v?.length ?? 0 })),
    };
  }, [all.data]);

  const columns: Column<UserRow>[] = [
    {
      key: "user", header: "المستخدم", value: (u) => u.fullName,
      render: (u) => (
        <span className="flex items-center gap-3">
          <span className={`grid size-9 shrink-0 place-items-center rounded-full text-xs font-bold ${u.isActive ? "bg-primary-soft text-primary" : "bg-surface-alt text-faint"}`}>
            {u.fullName.split(" ").slice(0, 2).map((w) => w[0]).join("")}
          </span>
          <span className="min-w-0">
            <span className="block truncate font-semibold">{u.fullName}</span>
            <span className="block font-mono text-xs text-faint" dir="ltr">{u.userName}</span>
          </span>
        </span>
      ),
    },
    {
      key: "roles", header: "الدور", value: (u) => u.roles.map(roleName).join("، "),
      render: (u) => <span className="flex flex-wrap gap-1">{u.roles.map((r) => <Badge key={r} tone={roleTone[r] ?? "slate"}>{roleName(r)}</Badge>)}</span>,
    },
    {
      key: "scope", header: "نطاق البيانات", value: (u) => scopeInfo[u.scopeLevel]?.label,
      render: (u) => (
        <span className="text-sm">
          {scopeInfo[u.scopeLevel]?.label}
          <span className="block text-xs text-faint">{scopeUnit(u, names) ?? "—"}</span>
        </span>
      ),
    },
    {
      key: "last", header: "آخر دخول", value: (u) => u.lastLoginAtUtc,
      render: (u) => (u.lastLoginAtUtc ? <span title={fmtDateTime(u.lastLoginAtUtc)}>{fmtRelative(u.lastLoginAtUtc)}</span> : <span className="text-faint">لم يدخل بعد</span>),
    },
    {
      key: "status", header: "الحالة", value: (u) => (u.isActive ? "نشط" : "موقوف"),
      render: (u) => (
        <span className="flex flex-wrap gap-1">
          {u.isLockedOut ? <Badge tone="amber" dot>مقفل مؤقتاً</Badge> : <Badge tone={u.isActive ? "green" : "slate"} dot>{u.isActive ? "نشط" : "موقوف"}</Badge>}
          {u.mustChangePassword && <Badge tone="blue">كلمة مرور مؤقتة</Badge>}
        </span>
      ),
    },
  ];

  return (
    <section className="space-y-5">
      <PageHeader title="المستخدمون" breadcrumb={["إدارة النظام", "المستخدمون"]} icon={<Users className="size-5" />}
        subtitle="الأدوار تحدد ما يُسمح به، ونطاق البيانات يحدد على من يُطبَّق. أي تعديل يسري فوراً على جلسات المستخدم المفتوحة."
        actions={canManage && <Button variant="primary" icon={<UserPlus className="size-4" />} onClick={() => setCreating(true)}>مستخدم جديد</Button>} />

      <div className="grid grid-cols-2 gap-3 lg:grid-cols-4">
        <StatCard className="stagger" style={stagger(0)} label="كل المستخدمين" value={stats.total} icon={<Users className="size-5" />} />
        <StatCard className="stagger" style={stagger(1)} label="نشطون" value={stats.active} tone="success" icon={<CheckCircle2 className="size-5" />} onClick={() => { setStatus("active"); setPage(1); }} />
        <StatCard className="stagger" style={stagger(2)} label="بكلمة مرور مؤقتة" value={stats.pendingPassword} tone="info" icon={<KeyRound className="size-5" />} hint="يغيّرونها عند أول دخول" />
        <StatCard className="stagger" style={stagger(3)} label="مقفلون مؤقتاً" value={stats.locked} tone="warning" icon={<Lock className="size-5" />} hint="محاولات دخول فاشلة متكررة" />
      </div>

      <FilterChips allLabel="كل الأدوار" total={stats.total} value={role} onChange={(v) => { setRole(v); setPage(1); }}
        options={stats.byRole.map((r) => ({ value: r.role, label: roleName(r.role), count: r.count }))} />

      <DataTable columns={columns} rows={users.data?.items} rowKey={(u) => u.id} total={users.data?.totalCount} page={page} pageSize={PAGE_SIZE}
        onPageChange={setPage} isLoading={users.isPending} error={users.error ? errorMessage(users.error) : null} exportName="users"
        onRowOpen={(u) => setSelected(u)} emptyText="لا مستخدمين مطابقين." quickSearch={false}
        filters={<>
          <div className="min-w-48 flex-1 sm:max-w-xs"><SearchInput value={search} onChange={(v) => { setSearch(v); setPage(1); }} placeholder="الاسم أو المستخدم أو الهاتف…" /></div>
          <Segmented aria-label="حالة الحساب" value={status} onChange={(v) => { setStatus(v); setPage(1); }}
            options={[{ value: "", label: "الكل" }, { value: "active", label: "النشطون" }, { value: "inactive", label: "الموقوفون" }]} />
        </>} />

      {o && selected && <UserDrawer user={selected} options={o} names={names} canManage={canManage} isMe={selected.id === me?.id}
        onClose={() => setSelected(null)} onChanged={(u) => { refresh(); if (u) setSelected(u); }} />}
      {o && <CreateUserModal open={creating} options={o} onClose={() => setCreating(false)} onCreated={() => { setCreating(false); refresh(); }} />}
    </section>
  );
}

type Names = { branch: Map<string, string>; team: Map<string, string>; warehouse: Map<string, string> };

function unitNames(o: AccessOptions | undefined): Names {
  return {
    branch: new Map(o?.branches.map((b) => [b.id, b.name]) ?? []),
    team: new Map(o?.teams.map((t) => [t.id, t.name]) ?? []),
    warehouse: new Map(o?.warehouses.map((w) => [w.id, w.name]) ?? []),
  };
}

function scopeUnit(u: Pick<UserRow, "scopeLevel" | "branchId" | "teamId" | "warehouseId">, n: Names): string | null {
  const branch = u.branchId ? n.branch.get(u.branchId) : null;
  if (u.scopeLevel === "Team" || u.scopeLevel === "Own") return [u.teamId ? n.team.get(u.teamId) : "بلا فريق", branch].filter(Boolean).join(" · ");
  if (u.scopeLevel === "Warehouse") return [u.warehouseId ? n.warehouse.get(u.warehouseId) : null, branch].filter(Boolean).join(" · ");
  if (u.scopeLevel === "Branch") return branch ?? null;
  return u.scopeLevel === "Company" ? "كل الفروع" : null;
}

// ---------------------------------------------------------------------------

function UserDrawer({ user, options, names, canManage, isMe, onClose, onChanged }: {
  user: UserRow; options: AccessOptions; names: Names; canManage: boolean; isMe: boolean; onClose: () => void; onChanged: (u?: UserRow) => void;
}) {
  const [tab, setTab] = useState<"access" | "permissions" | "devices">("access");
  const [resetting, setResetting] = useState(false);
  const active = useAction({
    run: () => identityApi.setActive(user.id, !user.isActive),
    success: () => [user.isActive ? `أُوقف ${user.fullName}` : `فُعّل ${user.fullName}`, user.isActive ? "انتهت جلساته المفتوحة فوراً." : undefined],
    failure: "تعذر تغيير الحالة",
    onSuccess: () => { onChanged({ ...user, isActive: !user.isActive }); },
  });

  return (
    <Drawer open onClose={onClose} title={user.fullName}
      subtitle={<span className="flex flex-wrap items-center gap-2"><span className="whitespace-nowrap font-mono" dir="ltr">{user.userName}</span>{user.email && <span dir="ltr">{user.email}</span>}{user.phoneNumber && <span dir="ltr">{user.phoneNumber}</span>}</span>}
      footer={canManage && (
        <>
          <Button icon={<KeyRound className="size-4" />} onClick={() => setResetting(true)}>كلمة مرور مؤقتة</Button>
          {!isMe && (
            <Button variant={user.isActive ? "danger" : "primary"} icon={user.isActive ? <Ban className="size-4" /> : <CheckCircle2 className="size-4" />}
              loading={active.isPending} onClick={async () => {
                if (user.isActive && !(await confirmAction({ title: `إيقاف ${user.fullName}`, message: "تنتهي جلساته المفتوحة فوراً ولا يستطيع الدخول حتى إعادة تفعيله.", confirmLabel: "إيقاف", danger: true }))) return;
                active.mutate();
              }}>
              {user.isActive ? "إيقاف الحساب" : "تفعيل الحساب"}
            </Button>
          )}
        </>
      )}>
      <Tabs active={tab} onChange={setTab} tabs={[
        { key: "access", label: "الأدوار والنطاق", icon: <ShieldCheck className="size-4" /> },
        { key: "permissions", label: "الصلاحيات", icon: <ShieldPlus className="size-4" /> },
        { key: "devices", label: "الأجهزة", icon: <Smartphone className="size-4" /> },
      ]} />
      <div className="pt-4">
        {tab === "access" && <AccessEditor user={user} options={options} names={names} readOnly={!canManage} onSaved={onChanged} />}
        {tab === "permissions" && <UserPermissionsPanel userId={user.id} isMe={isMe} />}
        {tab === "devices" && <DevicesPanel userId={user.id} canManage={canManage} />}
      </div>
      <ResetPasswordModal user={resetting ? user : null} onClose={() => setResetting(false)} />
    </Drawer>
  );
}

/** محرر الأدوار والنطاق، مع معاينة صلاحيات الأدوار والتعارضات قبل الحفظ (الخادم يتحقق مرة أخرى). الإضافية في تبويبها. */
function AccessEditor({ user, options, names, readOnly, onSaved }: {
  user: UserRow | null; options: AccessOptions; names: Names; readOnly?: boolean; onSaved?: (u?: UserRow) => void;
}) {
  const [access, setAccess] = useState<AccessInput>(() => ({
    roles: user?.roles ?? [], scopeLevel: user?.scopeLevel ?? "Own", branchId: user?.branchId ?? options.branches[0]?.id ?? null,
    teamId: user?.teamId ?? null, warehouseId: user?.warehouseId ?? null,
  }));
  const save = useAction({
    run: () => identityApi.updateAccess(user!.id, clean(access)),
    success: () => ["حُفظ الوصول", "سرى فوراً: جلسة المستخدم المفتوحة تتجدد بصلاحياته الجديدة."],
    failure: "تعذر الحفظ",
    onSuccess: () => { onSaved?.({ ...user!, ...clean(access) }); },
  });
  const dirty = !!user && JSON.stringify(clean(access)) !== JSON.stringify(clean({ roles: user.roles, scopeLevel: user.scopeLevel, branchId: user.branchId, teamId: user.teamId, warehouseId: user.warehouseId }));

  return (
    <div className="space-y-5">
      <AccessFields access={access} onChange={setAccess} options={options} names={names} readOnly={readOnly} />
      {user && !readOnly && (
        <div className="flex items-center justify-end gap-2 border-t border-line pt-4">
          {dirty && <span className="me-auto text-xs text-warning">تغييرات غير محفوظة</span>}
          <Button variant="primary" icon={<ShieldCheck className="size-4" />} disabled={!dirty} loading={save.isPending} onClick={() => save.mutate()}>حفظ الوصول</Button>
        </div>
      )}
    </div>
  );
}

/** الحقول لا تُرسل وحدات لا يحتاجها مستوى النطاق (لا فريق لمستوى الفرع مثلاً). */
function clean(a: AccessInput): AccessInput {
  const needs = scopeInfo[a.scopeLevel]?.needs ?? [];
  return {
    roles: [...a.roles].sort(), scopeLevel: a.scopeLevel,
    branchId: needs.includes("branch") || a.scopeLevel === "Company" ? a.branchId : null,
    teamId: needs.includes("team") ? a.teamId : null,
    warehouseId: needs.includes("warehouse") ? a.warehouseId : null,
  };
}

function AccessFields({ access, onChange, options, names, readOnly }: {
  access: AccessInput; onChange: (a: AccessInput) => void; options: AccessOptions; names: Names; readOnly?: boolean;
}) {
  // الأسماء العربية للصلاحيات (الرمز التقني في التلميح فقط)؛ نفس مفتاح شاشة الأدوار فلا طلب إضافي
  const catalog = useQuery({ queryKey: ["identity", "permissions"], queryFn: identityApi.catalog, staleTime: Infinity });
  const nameOf = (code: string) => catalog.data?.find((p) => p.code === code)?.arabicName ?? code;
  const set = (patch: Partial<AccessInput>) => onChange({ ...access, ...patch });
  const toggleRole = (name: string) => {
    const roles = access.roles.includes(name) ? access.roles.filter((r) => r !== name) : [...access.roles, name];
    set({ roles, scopeLevel: roles.length ? defaultScopeOf(roles, options.roles) : access.scopeLevel });
  };

  const effective = useMemo(() => new Set(access.roles.flatMap((r) => options.roles.find((o) => o.name === r)?.permissions ?? [])), [access.roles, options.roles]);
  const conflicts = options.conflictingPairs.filter(([a, b]) => effective.has(a) && effective.has(b));
  const mixesAdmin = access.roles.some((r) => !options.roles.find((o) => o.name === r)?.isCommercial) && access.roles.some((r) => options.roles.find((o) => o.name === r)?.isCommercial);
  const needs = scopeInfo[access.scopeLevel]?.needs ?? [];
  const teams = options.teams.filter((t) => !access.branchId || t.branchId === access.branchId);
  const warehouses = options.warehouses.filter((w) => !access.branchId || w.branchId === access.branchId);
  const missing = needs.filter((n) => (n === "branch" && !access.branchId) || (n === "team" && !access.teamId) || (n === "warehouse" && !access.warehouseId));
  const grouped = Object.groupBy([...effective].sort(), (p) => p.split(".")[0]!);

  return (
    <div className="space-y-5">
      <div>
        <p className="mb-2 text-sm font-semibold">الأدوار</p>
        <div className="grid grid-cols-1 gap-2 sm:grid-cols-2">
          {[...options.roles].sort(byHierarchy).map((r) => {
            const on = access.roles.includes(r.name);
            return (
              <button key={r.name} type="button" disabled={readOnly} onClick={() => toggleRole(r.name)}
                className={`rounded-xl p-3 text-start ring-1 transition ${on ? "bg-primary-soft ring-primary" : "ring-line hover:bg-surface-alt"} disabled:cursor-default`}>
                <span className="flex items-center justify-between gap-2">
                  <b className={on ? "text-primary" : ""}>{r.arabicName}</b>
                  {on && <CheckCircle2 className="size-4 text-primary" />}
                </span>
                <span className="mt-0.5 block text-xs text-muted">{r.permissions.length} صلاحية · نطاقه {scopeInfo[r.defaultScope]?.label}</span>
              </button>
            );
          })}
        </div>
        {mixesAdmin && <Warning text="لا يُجمع دور إداري/تقني مع دور تجاري لنفس المستخدم (BR-03): سيرفض الخادم الحفظ." />}
        {conflicts.map(([a, b]) => <Warning key={a + b} text={`صلاحيتان متعارضتان (فصل المهام): ${a} و ${b}. سيرفض الخادم الحفظ.`} />)}
      </div>

      <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
        <Field label="نطاق البيانات" hint={scopeInfo[access.scopeLevel]?.hint}>
          <SelectInput value={access.scopeLevel} disabled={readOnly} onChange={(e) => set({ scopeLevel: e.target.value as ScopeLevel })}
            options={(Object.keys(scopeInfo) as ScopeLevel[]).map((s) => ({ value: s, label: scopeInfo[s].label }))} />
        </Field>
        {(needs.includes("branch") || access.scopeLevel === "Company") && (
          <Field label="الفرع">
            <SelectInput value={access.branchId ?? ""} disabled={readOnly} onChange={(e) => set({ branchId: e.target.value || null, teamId: null, warehouseId: null })}
              placeholder="اختر الفرع" options={options.branches.map((b) => ({ value: b.id, label: b.name }))} />
          </Field>
        )}
        {needs.includes("team") && (
          <Field label="الفريق" hint="نقل المناديب بين الفرق يتم عادة من شاشة «توزيع الفرق» لمدير المبيعات">
            <SelectInput value={access.teamId ?? ""} disabled={readOnly} onChange={(e) => set({ teamId: e.target.value || null })}
              placeholder="اختر الفريق" options={teams.map((t) => ({ value: t.id, label: t.detail ? `${t.name} · ${t.detail}` : t.name }))} />
          </Field>
        )}
        {needs.includes("warehouse") && (
          <Field label="المستودع">
            <SelectInput value={access.warehouseId ?? ""} disabled={readOnly} onChange={(e) => set({ warehouseId: e.target.value || null })}
              placeholder="اختر المستودع" options={warehouses.map((w) => ({ value: w.id, label: w.name }))} />
          </Field>
        )}
      </div>
      {missing.length > 0 && !readOnly && <Warning text={`نطاق «${scopeInfo[access.scopeLevel].label}» يتطلب تحديد ${missing.map((m) => ({ branch: "الفرع", team: "الفريق", warehouse: "المستودع" })[m]).join(" و")}.`} />}

      <div>
        <p className="mb-2 flex items-center justify-between text-sm font-semibold">
          صلاحيات أدواره <span className="text-xs font-normal text-muted">{effective.size} صلاحية · والإضافية في تبويب «الصلاحيات» · تُطبَّق على {scopeUnit({ ...access }, names) ?? scopeInfo[access.scopeLevel].label}</span>
        </p>
        {effective.size === 0 ? (
          <p className="rounded-lg bg-surface-alt p-3 text-sm text-faint">اختر دوراً واحداً على الأقل.</p>
        ) : (
          <div className="grid grid-cols-1 gap-2 sm:grid-cols-2">
            {Object.entries(grouped).map(([module, codes]) => (
              <div key={module} className="rounded-lg bg-surface-alt p-2.5">
                <p className="text-xs font-bold text-muted">{moduleNames[module] ?? module} <span className="tabular-nums text-faint">({codes?.length})</span></p>
                <ul className="mt-1 space-y-0.5 text-xs text-fg">{codes?.map((c) => <li key={c} title={c}>{nameOf(c)}</li>)}</ul>
              </div>
            ))}
          </div>
        )}
      </div>
    </div>
  );
}

function Warning({ text }: { text: string }) {
  return <p className="mt-2 flex items-start gap-2 rounded-lg bg-warning-soft p-2.5 text-xs text-warning"><AlertTriangle className="mt-0.5 size-3.5 shrink-0" />{text}</p>;
}

function CreateUserModal({ open, options, onClose, onCreated }: { open: boolean; options: AccessOptions; onClose: () => void; onCreated: () => void }) {
  const names = useMemo(() => unitNames(options), [options]);
  const [form, setForm] = useState({ userName: "", fullName: "", email: "", phoneNumber: "", temporaryPassword: temporaryPassword() });
  const [access, setAccess] = useState<AccessInput>({ roles: [], scopeLevel: "Own", branchId: options.branches[0]?.id ?? null, teamId: null, warehouseId: null });
  useEffect(() => {
    if (open) {
      setForm({ userName: "", fullName: "", email: "", phoneNumber: "", temporaryPassword: temporaryPassword() });
      setAccess({ roles: [], scopeLevel: "Own", branchId: options.branches[0]?.id ?? null, teamId: null, warehouseId: null });
    }
  }, [open, options.branches]);
  const create = useAction({
    run: () => identityApi.create({ ...form, email: form.email || null, phoneNumber: form.phoneNumber || null, ...clean(access) }),
    success: () => [`أُنشئ المستخدم ${form.fullName}`, `كلمة المرور المؤقتة: ${form.temporaryPassword} — يُلزم بتغييرها عند أول دخول.`],
    failure: "تعذر إنشاء المستخدم",
    onSuccess: () => { onCreated(); },
  });

  return (
    <FormModal open={open} onClose={onClose} size="lg" title="مستخدم جديد"
      submitLabel="إنشاء" submitIcon={<Plus className="size-4" />} submitting={create.isPending} canSubmit={!(!form.userName || !form.fullName || access.roles.length === 0)} onSubmit={() => create.mutate()}>
      <div className="space-y-5">
        <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
          <Field label="اسم المستخدم" required hint="حروف لاتينية وأرقام و . _ -"><TextInput dir="ltr" value={form.userName} onChange={(e) => setForm({ ...form, userName: e.target.value })} autoFocus /></Field>
          <Field label="الاسم الكامل" required><TextInput value={form.fullName} onChange={(e) => setForm({ ...form, fullName: e.target.value })} /></Field>
          <Field label="البريد الإلكتروني"><TextInput dir="ltr" value={form.email} onChange={(e) => setForm({ ...form, email: e.target.value })} /></Field>
          <Field label="الهاتف"><TextInput dir="ltr" value={form.phoneNumber} onChange={(e) => setForm({ ...form, phoneNumber: e.target.value })} /></Field>
          <Field label="كلمة مرور مؤقتة" hint="يُلزم المستخدم بتغييرها عند أول دخول">
            <span className="flex gap-2">
              <TextInput dir="ltr" value={form.temporaryPassword} onChange={(e) => setForm({ ...form, temporaryPassword: e.target.value })} className="font-mono" />
              <Button size="sm" onClick={() => setForm({ ...form, temporaryPassword: temporaryPassword() })}>توليد</Button>
            </span>
          </Field>
        </div>
        <AccessFields access={access} onChange={setAccess} options={options} names={names} />
      </div>
    </FormModal>
  );
}

function ResetPasswordModal({ user, onClose }: { user: UserRow | null; onClose: () => void }) {
  const [password, setPassword] = useState(temporaryPassword);
  const reset = useAction({
    run: () => identityApi.resetPassword(user!.id, password),
    success: () => ["عُيّنت كلمة مرور مؤقتة", `${user!.fullName}: ${password}`],
    failure: "تعذر التعيين",
    onSuccess: () => { onClose(); },
  });
  return (
    <FormModal open={!!user} onClose={onClose} title={`كلمة مرور مؤقتة: ${user?.fullName ?? ""}`} submitLabel="تعيين"
      submitting={reset.isPending} onSubmit={() => reset.mutate()}>
      <p className="mb-3 text-sm text-muted">يُفك القفل المؤقت إن وُجد، ويُلزم المستخدم بتغييرها عند الدخول. سلّمها له بقناة آمنة.</p>
      <span className="flex gap-2">
        <TextInput dir="ltr" value={password} onChange={(e) => setPassword(e.target.value)} className="font-mono" />
        <Button size="sm" icon={<Copy className="size-3.5" />} onClick={() => void navigator.clipboard?.writeText(password)}>نسخ</Button>
      </span>
    </FormModal>
  );
}

function DevicesPanel({ userId, canManage }: { userId: string; canManage: boolean }) {
  const devices = useQuery({ queryKey: ["identity", "devices", userId], queryFn: () => identityApi.devices(userId) });
  const set = useAction({
    run: (d: { id: string; approved: boolean; blocked: boolean }) => identityApi.setDevice(userId, d.id, d.approved, d.blocked),
    failure: "تعذر التحديث",
    invalidate: [["identity", "devices", userId]],
  });
  if (devices.isPending) return <p className="py-6 text-center text-sm text-faint">…</p>;
  if (!devices.data?.length) return <p className="py-6 text-center text-sm text-faint">لم يسجّل دخولاً من أي جهاز بعد.</p>;
  return (
    <ul className="space-y-2">
      {devices.data.map((d) => (
        <li key={d.id} className="flex items-center gap-3 rounded-xl p-3 ring-1 ring-line">
          <span className="grid size-10 place-items-center rounded-lg bg-surface-alt text-muted">{d.platform === "web" ? <Laptop className="size-5" /> : <Smartphone className="size-5" />}</span>
          <span className="min-w-0 flex-1">
            <b className="block truncate text-sm">{d.deviceName ?? d.platform}</b>
            <span className="text-xs text-faint">أول ظهور {fmtDateTime(d.firstSeenUtc)} · آخر نشاط {fmtRelative(d.lastSeenUtc)}</span>
          </span>
          {d.isBlocked ? <Badge tone="red">محظور</Badge> : d.isApproved ? <Badge tone="green">معتمد</Badge> : <Badge tone="amber">بانتظار الاعتماد</Badge>}
          {canManage && (d.isBlocked
            ? <Button size="sm" onClick={() => set.mutate({ id: d.id, approved: true, blocked: false })}>رفع الحظر</Button>
            : <Button size="sm" variant="danger" onClick={async () => (await confirmAction({ title: "حظر الجهاز", message: "تنتهي جلساته فوراً ولا يُقبل الدخول منه.", confirmLabel: "حظر", danger: true })) && set.mutate({ id: d.id, approved: d.isApproved, blocked: true })}>حظر</Button>)}
        </li>
      ))}
    </ul>
  );
}

