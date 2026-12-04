import { useMemo, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { CalendarClock, ShieldMinus, ShieldPlus } from "lucide-react";
import { can, errorMessage, Permissions } from "@smartrep/shared";
import { useAuth } from "../../lib/auth";
import { useAction } from "../../lib/use-action";
import { fmtDate, fmtDateTime, toIso } from "../../lib/format";
import { Button } from "../../components/ui/button";
import { DataTable, type Column } from "../../components/ui/data-table";
import { DateInput } from "../../components/ui/date-picker";
import { Badge, Field, SelectInput, TextArea } from "../../components/ui/fields";
import { FormModal } from "../../components/ui/form-modal";
import { PageHeader } from "../../components/ui/page-header";
import { Segmented } from "../../components/ui/segmented";
import { grantStatusInfo, identityApi, moduleNames, type GrantStatus, type PermissionGrantItem } from "./identity-api";

const PAGE_SIZE = 20;
const REASON_MIN = 5;
const REASON_MAX = 300;

const statusOf = (g: PermissionGrantItem) => (g.status in grantStatusInfo ? (g.status as GrantStatus) : "Expired");
const reasonOk = (r: string) => r.trim().length >= REASON_MIN && r.trim().length <= REASON_MAX;

/**
 * صلاحيات موظف واحد في لوحته (ADR-0006): الأساسية من أدواره، والإضافية بسببها ومانحها ومدتها وحالتها، والفعلية مجموعهما.
 * المنح والسحب لمن يملك `identity.permissions.grant`، بسبب إلزامي؛ والخادم يطبق القيود الأربعة، والقائمة لا تعرض إلا ما يجوز.
 */
export function UserPermissionsPanel({ userId, isMe }: { userId: string; isMe: boolean }) {
  const { user: me } = useAuth();
  const canGrant = can(me, Permissions.identity.permissionsGrant);
  const data = useQuery({ queryKey: ["identity", "user-permissions", userId], queryFn: () => identityApi.userPermissions(userId) });
  const catalog = useQuery({ queryKey: ["identity", "permissions"], queryFn: identityApi.catalog, staleTime: Infinity });
  const nameOf = (code: string) => catalog.data?.find((p) => p.code === code)?.arabicName ?? code;
  const [granting, setGranting] = useState(false);
  const [revoking, setRevoking] = useState<PermissionGrantItem | null>(null);

  if (data.isPending) return <p className="py-6 text-center text-sm text-faint">…</p>;
  if (data.error) return <p className="rounded-lg bg-danger-soft p-3 text-sm text-danger">{errorMessage(data.error)}</p>;
  const p = data.data;
  const active = p.additional.filter((g) => statusOf(g) === "Active");

  return (
    <div className="space-y-5">
      <div className="grid grid-cols-3 gap-2 text-center">
        <Count label="من أدواره" value={p.basic.length} />
        <Count label="إضافية سارية" value={active.length} />
        <Count label="الفعلية" value={p.effective.length} strong />
      </div>

      <div>
        <div className="mb-2 flex items-center justify-between gap-2">
          <p className="text-sm font-semibold">الصلاحيات الإضافية</p>
          {canGrant && !isMe && p.isActive && (
            <Button size="sm" icon={<ShieldPlus className="size-4" />} disabled={p.grantable.length === 0} onClick={() => setGranting(true)}>منح صلاحية</Button>
          )}
        </div>
        {isMe && canGrant && <p className="mb-2 text-xs text-muted">لا يمنح أحد نفسه صلاحية؛ يمنحها له مانح آخر.</p>}
        {p.additional.length === 0 ? (
          <p className="rounded-lg bg-surface-alt p-3 text-sm text-faint">لا صلاحيات إضافية: صلاحياته هي صلاحيات أدواره.</p>
        ) : (
          <ul className="space-y-2">
            {p.additional.map((g) => {
              const status = statusOf(g);
              return (
                <li key={g.id} className="rounded-xl p-3 ring-1 ring-line">
                  <span className="flex flex-wrap items-center justify-between gap-2">
                    <b className="text-sm" title={g.permission}>{g.permissionName}</b>
                    <Badge tone={grantStatusInfo[status].tone} dot>{grantStatusInfo[status].label}</Badge>
                  </span>
                  <span className="mt-1 block text-xs text-muted">«{g.reason}»</span>
                  <span className="mt-1 block text-xs text-faint">
                    منحها {g.grantedByName} في {fmtDateTime(g.grantedAtUtc)}
                    {g.expiresAtUtc ? ` · ${status === "Active" ? "تنتهي" : "انتهت"} ${fmtDateTime(g.expiresAtUtc)}` : " · بلا مدة"}
                  </span>
                  {status === "Revoked" && (
                    <span className="mt-1 block text-xs text-danger">سحبها {g.revokedByName}{g.endedAtUtc ? ` في ${fmtDateTime(g.endedAtUtc)}` : ""}: «{g.revokeReason}»</span>
                  )}
                  {status === "Active" && canGrant && (
                    <span className="mt-2 flex justify-end">
                      <Button size="sm" variant="danger" icon={<ShieldMinus className="size-4" />} onClick={() => setRevoking(g)}>سحب</Button>
                    </span>
                  )}
                </li>
              );
            })}
          </ul>
        )}
      </div>

      <div>
        <p className="mb-2 text-sm font-semibold">من أدواره <span className="text-xs font-normal text-muted">(ثابتة، تُرى في «الأدوار والصلاحيات»)</span></p>
        <ul className="flex flex-wrap gap-1.5">
          {p.basic.map((c) => <li key={c} title={c} className="rounded-md bg-surface-alt px-2 py-1 text-xs">{nameOf(c)}</li>)}
        </ul>
      </div>

      <GrantModal open={granting} userId={userId} fullName={p.fullName} grantable={p.grantable} catalogName={nameOf}
        moduleOf={(c) => catalog.data?.find((x) => x.code === c)?.module ?? c.split(".")[0]!} onClose={() => setGranting(false)} />
      <RevokeModal grant={revoking} onClose={() => setRevoking(null)} />
    </div>
  );
}

function Count({ label, value, strong }: { label: string; value: number; strong?: boolean }) {
  return (
    <div className={`rounded-xl p-3 ring-1 ${strong ? "bg-primary-soft ring-primary/30" : "ring-line"}`}>
      <b className={`block text-xl tabular-nums ${strong ? "text-primary" : ""}`}>{value}</b>
      <span className="text-xs text-muted">{label}</span>
    </div>
  );
}

function GrantModal({ open, userId, fullName, grantable, catalogName, moduleOf, onClose }: {
  open: boolean; userId: string; fullName: string; grantable: string[]; catalogName: (code: string) => string; moduleOf: (code: string) => string;
  onClose: () => void;
}) {
  const [permission, setPermission] = useState("");
  const [reason, setReason] = useState("");
  const [until, setUntil] = useState("");
  const close = () => { setPermission(""); setReason(""); setUntil(""); onClose(); };
  const grant = useAction({
    // المدة حتى نهاية اليوم المختار بتوقيت المستخدم
    run: () => identityApi.grant(userId, { permission, reason: reason.trim(), expiresAtUtc: until ? new Date(`${until}T23:59:59`).toISOString() : null }),
    success: () => [`مُنحت «${catalogName(permission)}» لـ ${fullName}`, "سرت فوراً: جلسته المفتوحة تتجدد بصلاحياته الجديدة."],
    failure: "تعذر المنح",
    invalidate: [["identity", "user-permissions", userId], ["identity", "grants"]],
    onSuccess: close,
  });
  const options = useMemo(
    () => [...grantable]
      .sort((a, b) => moduleOf(a).localeCompare(moduleOf(b)) || catalogName(a).localeCompare(catalogName(b), "ar"))
      .map((c) => ({ value: c, label: `${moduleNames[moduleOf(c)] ?? moduleOf(c)} — ${catalogName(c)}` })),
    [grantable, catalogName, moduleOf],
  );
  const tomorrow = new Date();
  tomorrow.setDate(tomorrow.getDate() + 1);

  return (
    <FormModal open={open} onClose={close} title={`صلاحية إضافية: ${fullName}`} submitLabel="منح" submitIcon={<ShieldPlus className="size-4" />}
      submitting={grant.isPending} canSubmit={!!permission && reasonOk(reason)} onSubmit={() => grant.mutate()}>
      <div className="space-y-4">
        <p className="text-sm text-muted">القائمة لا تعرض إلا ما يجوز منحه له: لا ما في أدواره أو سارٍ له، ولا ما يعارض صلاحياته (فصل المهام)، ولا صلاحيات التحكم في الوصول.</p>
        <Field label="الصلاحية" required>
          <SelectInput value={permission} onChange={(e) => setPermission(e.target.value)} placeholder="اختر الصلاحية" options={options} />
        </Field>
        <Field label="السبب" required hint={`من ${REASON_MIN} إلى ${REASON_MAX} حرف؛ يُحفظ مع المنح ويظهر في سجله`}>
          <TextArea value={reason} maxLength={REASON_MAX} onChange={(e) => setReason(e.target.value)} placeholder="مثل: يغطي مدير الفرع في إجازته" />
        </Field>
        <Field label="حتى" hint="اختياري؛ تسقط في نهاية اليوم المختار دون تدخل. وبلا تاريخ تبقى حتى تُسحب">
          <span className="flex items-center gap-2">
            <CalendarClock className="size-4 text-muted" />
            <DateInput value={until} min={toIso(tomorrow)} onChange={(e) => setUntil(e.target.value)} aria-label="تاريخ الانتهاء" />
          </span>
        </Field>
      </div>
    </FormModal>
  );
}

function RevokeModal({ grant, onClose }: { grant: PermissionGrantItem | null; onClose: () => void }) {
  const [reason, setReason] = useState("");
  const close = () => { setReason(""); onClose(); };
  const revoke = useAction({
    run: () => identityApi.revoke(grant!.id, reason.trim()),
    success: () => [`سُحبت «${grant!.permissionName}» من ${grant!.fullName}`, "سرى فوراً على جلسته المفتوحة."],
    failure: "تعذر السحب",
    invalidate: [["identity", "user-permissions", grant?.userId ?? ""], ["identity", "grants"]],
    onSuccess: close,
  });
  return (
    <FormModal open={!!grant} onClose={close} title={`سحب صلاحية: ${grant?.permissionName ?? ""}`} submitLabel="سحب" danger
      submitIcon={<ShieldMinus className="size-4" />} submitting={revoke.isPending} canSubmit={reasonOk(reason)} onSubmit={() => revoke.mutate()}>
      <p className="mb-3 text-sm text-muted">من {grant?.fullName}. تسقط فوراً من جلسته المفتوحة، ويبقى المنح والسحب في السجل.</p>
      <Field label="سبب السحب" required hint={`من ${REASON_MIN} إلى ${REASON_MAX} حرف`}>
        <TextArea value={reason} maxLength={REASON_MAX} onChange={(e) => setReason(e.target.value)} autoFocus />
      </Field>
    </FormModal>
  );
}

/** سجل الصلاحيات الإضافية في الشركة: من مُنح ماذا ولماذا ومن منح ومتى تنتهي، وما سُحب وسببه. */
export function PermissionGrantsScreen() {
  const { user: me } = useAuth();
  const canGrant = can(me, Permissions.identity.permissionsGrant);
  const [page, setPage] = useState(1);
  const [status, setStatus] = useState<"" | GrantStatus>("Active");
  const [revoking, setRevoking] = useState<PermissionGrantItem | null>(null);
  const grants = useQuery({
    queryKey: ["identity", "grants", page, status],
    queryFn: () => identityApi.grants({ page, pageSize: PAGE_SIZE, status: status || undefined }),
    placeholderData: (p) => p,
  });

  const columns: Column<PermissionGrantItem>[] = [
    {
      key: "user", header: "الموظف", value: (g) => g.fullName,
      render: (g) => <span><b className="block">{g.fullName}</b><span className="font-mono text-xs text-faint" dir="ltr">{g.userName}</span></span>,
    },
    { key: "permission", header: "الصلاحية", value: (g) => g.permissionName, render: (g) => <span title={g.permission}>{g.permissionName}</span> },
    { key: "reason", header: "السبب", value: (g) => g.reason, render: (g) => <span className="text-sm text-muted">{g.reason}</span> },
    {
      key: "granted", header: "المانح", value: (g) => g.grantedAtUtc,
      render: (g) => <span className="text-sm">{g.grantedByName}<span className="block text-xs text-faint">{fmtDateTime(g.grantedAtUtc)}</span></span>,
    },
    { key: "until", header: "حتى", value: (g) => g.expiresAtUtc, render: (g) => (g.expiresAtUtc ? fmtDate(g.expiresAtUtc) : <span className="text-faint">حتى تُسحب</span>) },
    {
      key: "status", header: "الحالة", value: (g) => grantStatusInfo[statusOf(g)].label,
      render: (g) => (
        <span>
          <Badge tone={grantStatusInfo[statusOf(g)].tone} dot>{grantStatusInfo[statusOf(g)].label}</Badge>
          {statusOf(g) === "Revoked" && <span className="mt-1 block text-xs text-faint">{g.revokedByName}: «{g.revokeReason}»</span>}
        </span>
      ),
    },
    {
      key: "actions", header: "", isAction: true,
      render: (g) => statusOf(g) === "Active" && canGrant
        ? <Button size="sm" variant="danger" icon={<ShieldMinus className="size-3.5" />} onClick={() => setRevoking(g)}>سحب</Button>
        : null,
    },
  ];

  return (
    <section className="space-y-5">
      <PageHeader title="الصلاحيات الإضافية" breadcrumb={["إدارة النظام", "الصلاحيات الإضافية"]} icon={<ShieldPlus className="size-5" />}
        subtitle="ما مُنح لموظفين بأعينهم فوق أدوارهم، بسبب ومدة. المنح من لوحة الموظف في شاشة المستخدمين، والسحب من هنا أو منها." />
      <DataTable columns={columns} rows={grants.data?.items} rowKey={(g) => g.id} total={grants.data?.totalCount} page={page} pageSize={PAGE_SIZE}
        onPageChange={setPage} isLoading={grants.isPending} error={grants.error ? errorMessage(grants.error) : null} exportName="permission-grants"
        emptyText={status === "Active" ? "لا صلاحيات إضافية سارية." : "لا شيء مطابق."} quickSearch={false}
        filters={<Segmented aria-label="حالة الصلاحية" value={status} onChange={(v) => { setStatus(v); setPage(1); }}
          options={[{ value: "Active", label: "السارية" }, { value: "Expired", label: "المنتهية" }, { value: "Revoked", label: "المسحوبة" }, { value: "", label: "الكل" }]} />} />
      <RevokeModal grant={revoking} onClose={() => setRevoking(null)} />
    </section>
  );
}
