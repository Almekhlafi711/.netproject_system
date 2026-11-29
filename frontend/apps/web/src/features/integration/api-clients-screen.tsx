import { useState } from "react";
import { useAction } from "../../lib/use-action";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Activity, Ban, Check, Clock3, Copy, KeyRound, Plus, RefreshCw, RotateCcw, ShieldAlert, ShieldCheck, Unplug } from "lucide-react";
import { errorMessage } from "@smartrep/shared";
import { api } from "../../lib/api";
import { fmtDate, fmtDateTime, fmtNumber, fmtRelative } from "../../lib/format";
import { Segmented } from "../../components/ui/segmented";
import { FormModal } from "../../components/ui/form-modal";
import { Button } from "../../components/ui/button";
import { Card, EmptyState, StatCard } from "../../components/ui/card";
import { Badge, Field, TextArea, TextInput } from "../../components/ui/fields";
import { Modal } from "../../components/ui/overlay";
import { PageHeader } from "../../components/ui/page-header";
import { Skeleton, stagger } from "../../components/ui/motion";

// ============================================================================
// عملاء الـ API (FR-42): أنظمة خارجية — ERP أساساً — تسحب دفعات الأيام المغلقة وتؤكد ترحيلها بمفتاح خاص بكل منها،
// بديلاً عن الدفع الليلي أو مكملاً له. المفتاح يظهر مرة واحدة ولا يُخزَّن إلا بصمته، ولكل عميل نطاقات محددة.
// ============================================================================

type ClientStatus = "Active" | "Expired" | "Revoked";

interface ApiClientView {
  id: string; name: string; notes: string | null; keyPrefix: string; scopes: string[]; status: ClientStatus; createdAtUtc: string; createdByName: string;
  keyIssuedAtUtc: string | null; expiresAtUtc: string | null; lastUsedAtUtc: string | null; lastUsedIp: string | null; usageCount: number;
  revokedAtUtc: string | null; revokedByName: string | null; revokeReason: string | null;
}

interface ApiClientsBoard { items: ApiClientView[]; active: number; usedLast24h: number; expiringSoon: number; revoked: number }

interface ApiClientIssued { id: string; name: string; key: string; keyPrefix: string; expiresAtUtc: string | null }

const clientsApi = {
  board: () => api.get<ApiClientsBoard>("/api/v1/integration/clients"),
  create: (body: { name: string; notes: string; scopes: string[]; expiresInDays: number | null }) => api.post<ApiClientIssued>("/api/v1/integration/clients", body),
  rotate: (id: string) => api.post<ApiClientIssued>(`/api/v1/integration/clients/${id}/rotate`),
  revoke: (id: string, reason: string) => api.post<void>(`/api/v1/integration/clients/${id}/revoke`, { reason }),
};

const scopeInfo: Record<string, { label: string; description: string }> = {
  "batches.read": { label: "قراءة الدفعات", description: "دفعات الأيام المغلقة بمستنداتها: فواتير وسندات قبض ومرتجعات وإشعارات دائنة." },
  "batches.ack": { label: "تأكيد الترحيل", description: "تأكيد ترحيل دفعة بمرجع قيدها في ERP، مرة واحدة لكل دفعة (BR-21)." },
};

const statusInfo: Record<ClientStatus, { label: string; tone: "green" | "amber" | "slate" }> = {
  Active: { label: "فعّال", tone: "green" },
  Expired: { label: "منتهي الصلاحية", tone: "amber" },
  Revoked: { label: "ملغى", tone: "slate" },
};

const expiries = [
  { days: 90, label: "90 يوماً" },
  { days: 180, label: "6 أشهر" },
  { days: 365, label: "سنة" },
  { days: null, label: "بلا انتهاء" },
] as const;

const baseUrl = () => `${window.location.origin}/api/v1/external`;

export function ApiClientsScreen() {
  // آخر استخدام يتغير من خارج المنصة (طلبات ERP)، فتُحدَّث القائمة دورياً
  const board = useQuery({ queryKey: ["integration", "clients"], queryFn: clientsApi.board, refetchInterval: 30_000 });
  const [creating, setCreating] = useState(false);
  const [issued, setIssued] = useState<ApiClientIssued | null>(null);
  const [rotating, setRotating] = useState<ApiClientView | null>(null);
  const [revoking, setRevoking] = useState<ApiClientView | null>(null);
  const b = board.data;
  const active = b?.items.filter((c) => c.status !== "Revoked") ?? [];
  const revoked = b?.items.filter((c) => c.status === "Revoked") ?? [];

  return (
    <section className="space-y-5">
      <PageHeader
        title="عملاء الـ API"
        icon={<KeyRound className="size-6" />}
        breadcrumb={["إدارة النظام", "عملاء الـ API"]}
        subtitle="أنظمة خارجية (مثل ERP) تسحب دفعات الأيام المغلقة وتؤكد ترحيلها بمفتاح خاص بكل منها. المفتاح يظهر مرة واحدة، ولا يُحفظ إلا بصمته."
        actions={<>
          <Button icon={<RefreshCw className={`size-4 ${board.isFetching ? "animate-spin" : ""}`} />} onClick={() => void board.refetch()} disabled={board.isFetching}>تحديث</Button>
          <Button variant="primary" icon={<Plus className="size-4" />} onClick={() => setCreating(true)}>عميل جديد</Button>
        </>}
      />

      {board.isPending ? (
        <div className="grid grid-cols-2 gap-3 lg:grid-cols-4">{[0, 1, 2, 3].map((i) => <Skeleton key={i} className="h-24" />)}</div>
      ) : board.error ? (
        <Card><EmptyState icon={<Unplug className="size-6" />} title="تعذر تحميل العملاء" description={errorMessage(board.error)} /></Card>
      ) : b && (
        <>
          <div className="grid grid-cols-2 gap-3 lg:grid-cols-4">
            <StatCard style={stagger(0)} className="stagger" label="عملاء فعّالون" value={b.active} tone="primary" icon={<ShieldCheck className="size-5" />} />
            <StatCard style={stagger(1)} className="stagger" label="استُخدموا آخر 24 ساعة" value={b.usedLast24h} tone="info" icon={<Activity className="size-5" />}
              hint={b.active ? `من ${b.active} فعّال` : undefined} />
            <StatCard style={stagger(2)} className="stagger" label="تنتهي خلال 30 يوماً" value={b.expiringSoon} tone={b.expiringSoon ? "warning" : "success"}
              icon={<Clock3 className="size-5" />} hint={b.expiringSoon ? "دوّر مفاتيحها أو جدّدها" : "لا شيء قريب"} />
            <StatCard style={stagger(3)} className="stagger" label="ملغون" value={b.revoked} tone="danger" icon={<Ban className="size-5" />} />
          </div>

          <div className="grid grid-cols-1 items-start gap-4 xl:grid-cols-[minmax(0,1fr)_380px]">
            <div className="space-y-3">
              {active.length === 0 ? (
                <Card>
                  <EmptyState icon={<KeyRound className="size-6" />} title="لا عملاء فعّالون"
                    description="أنشئ عميلاً لنظام ERP ليسحب الدفعات بنفسه، أو اكتفِ بالتصدير الليلي من «التكامل مع ERP»."
                    action={<Button variant="primary" icon={<Plus className="size-4" />} onClick={() => setCreating(true)}>عميل جديد</Button>} />
                </Card>
              ) : active.map((c, i) => <ClientCard key={c.id} client={c} index={i} onRotate={() => setRotating(c)} onRevoke={() => setRevoking(c)} />)}

              {revoked.length > 0 && (
                <details className="group rounded-lg bg-surface ring-1 ring-line">
                  <summary className="cursor-pointer select-none px-4 py-3 text-sm font-semibold text-muted">العملاء الملغون ({revoked.length})</summary>
                  <ul className="divide-y divide-line border-t border-line">
                    {revoked.map((c) => (
                      <li key={c.id} className="flex flex-wrap items-center justify-between gap-2 px-4 py-2.5 text-sm">
                        <span className="min-w-0">
                          <b className="text-muted line-through decoration-faint">{c.name}</b>
                          <span className="whitespace-nowrap ms-2 font-mono text-[11px] text-faint" dir="ltr">srk_{c.keyPrefix}_…</span>
                          <span className="block text-xs text-faint">{c.revokeReason}</span>
                        </span>
                        <span className="text-xs text-faint">ألغاه {c.revokedByName} · {c.revokedAtUtc && fmtDate(c.revokedAtUtc)}</span>
                      </li>
                    ))}
                  </ul>
                </details>
              )}
            </div>

            <IntegrationGuide />
          </div>
        </>
      )}

      <CreateClientModal open={creating} onClose={() => setCreating(false)} onIssued={(r) => { setCreating(false); setIssued(r); }} />
      <RotateModal client={rotating} onClose={() => setRotating(null)} onIssued={(r) => { setRotating(null); setIssued(r); }} />
      <RevokeModal client={revoking} onClose={() => setRevoking(null)} />
      <KeyModal issued={issued} onClose={() => setIssued(null)} />
    </section>
  );
}

function ClientCard({ client: c, index, onRotate, onRevoke }: { client: ApiClientView; index: number; onRotate: () => void; onRevoke: () => void }) {
  const s = statusInfo[c.status];
  const soon = c.expiresAtUtc && new Date(c.expiresAtUtc).getTime() - Date.now() < 30 * 86_400_000;
  return (
    <Card className="stagger" style={stagger(index)}>
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div className="flex min-w-0 items-start gap-3">
          <span className="grid size-10 shrink-0 place-items-center rounded-lg bg-primary-soft text-primary"><KeyRound className="size-5" /></span>
          <div className="min-w-0">
            <div className="flex flex-wrap items-center gap-2">
              <h3 className="font-bold text-fg">{c.name}</h3>
              <Badge tone={s.tone} dot>{s.label}</Badge>
            </div>
            <p className="mt-0.5 font-mono text-xs text-muted" dir="ltr">srk_{c.keyPrefix}_••••••••</p>
            {c.notes && <p className="mt-1 text-xs text-muted">{c.notes}</p>}
          </div>
        </div>
        <div className="flex gap-2">
          <Button size="sm" icon={<RotateCcw className="size-3.5" />} onClick={onRotate}>تدوير المفتاح</Button>
          <Button size="sm" variant="danger" icon={<Ban className="size-3.5" />} onClick={onRevoke}>إلغاء</Button>
        </div>
      </div>

      <div className="mt-3 flex flex-wrap gap-1.5">
        {c.scopes.map((sc) => <Badge key={sc} tone="blue">{scopeInfo[sc]?.label ?? sc}</Badge>)}
      </div>

      <dl className="mt-3 grid grid-cols-2 gap-3 border-t border-line pt-3 text-xs sm:grid-cols-4">
        <div>
          <dt className="text-faint">آخر استخدام</dt>
          <dd className="font-semibold text-fg">{c.lastUsedAtUtc ? fmtRelative(c.lastUsedAtUtc) : "لم يُستخدم بعد"}</dd>
          {c.lastUsedIp && <dd className="font-mono text-[11px] text-faint" dir="ltr">{c.lastUsedIp}</dd>}
        </div>
        <div>
          <dt className="text-faint">الطلبات</dt>
          <dd className="font-semibold tabular-nums text-fg">{fmtNumber(c.usageCount, 0)}</dd>
        </div>
        <div>
          <dt className="text-faint">الصلاحية</dt>
          <dd className={`font-semibold ${c.status === "Expired" ? "text-danger" : soon ? "text-warning" : "text-fg"}`}>
            {c.expiresAtUtc ? (c.status === "Expired" ? `انتهت ${fmtDate(c.expiresAtUtc)}` : `حتى ${fmtDate(c.expiresAtUtc)}`) : "بلا انتهاء"}
          </dd>
        </div>
        <div>
          <dt className="text-faint">المفتاح الحالي</dt>
          <dd className="font-semibold text-fg">{c.keyIssuedAtUtc ? fmtDate(c.keyIssuedAtUtc) : "—"}</dd>
          <dd className="text-[11px] text-faint">أنشأه {c.createdByName}</dd>
        </div>
      </dl>
    </Card>
  );
}

/** دليل الربط: ما يحتاجه مطوّر ERP دون مغادرة الشاشة. */
function IntegrationGuide() {
  const endpoints = [
    { method: "GET", path: "/ping", scope: null, note: "فحص المفتاح ونطاقاته" },
    { method: "GET", path: "/batches?since=2026-11-01&status=Pending", scope: "batches.read", note: "الدفعات المنتظرة منذ تاريخ" },
    { method: "GET", path: "/batches/{id}", scope: "batches.read", note: "الدفعة بأسطرها" },
    { method: "POST", path: "/batches/{id}/ack", scope: "batches.ack", note: "{ \"erpReference\": \"JV-1029\" }" },
  ];
  return (
    <Card className="xl:sticky xl:top-4">
      <h2 className="font-bold text-fg">دليل الربط</h2>
      <p className="mt-0.5 text-xs text-muted">يُرسل المفتاح في كل طلب بالترويسة <code className="rounded bg-surface-alt px-1 font-mono" dir="ltr">X-Api-Key</code>. الحد 120 طلباً في الدقيقة لكل عميل.</p>
      <p className="mt-3 text-[11px] font-semibold text-faint">العنوان الأساسي</p>
      <code className="mt-1 block break-all rounded-md bg-surface-alt px-2.5 py-2 font-mono text-xs text-fg" dir="ltr">{baseUrl()}</code>
      <ul className="mt-3 space-y-2">
        {endpoints.map((e) => (
          <li key={e.path} className="rounded-md ring-1 ring-line px-2.5 py-2">
            <div className="flex items-center gap-2" dir="ltr">
              <span className={`rounded px-1.5 py-0.5 font-mono text-[10px] font-bold ${e.method === "GET" ? "bg-info-soft text-info" : "bg-success-soft text-success"}`}>{e.method}</span>
              <code className="min-w-0 truncate font-mono text-xs text-fg" title={e.path}>{e.path}</code>
            </div>
            <p className="mt-1 flex flex-wrap items-center gap-1.5 text-[11px] text-muted">
              {e.scope ? <Badge tone="blue">{scopeInfo[e.scope]?.label ?? e.scope}</Badge> : <Badge tone="slate">أي مفتاح فعّال</Badge>}
              <span dir={e.note.startsWith("{") ? "ltr" : undefined} className={e.note.startsWith("{") ? "font-mono" : ""}>{e.note}</span>
            </p>
          </li>
        ))}
      </ul>
      <div className="mt-3 rounded-md bg-warning-soft px-3 py-2 text-[11px] leading-5 text-warning">
        لا تُبنى الدفعة إلا ليوم منقضٍ، وتأكيدها مرة واحدة: إعادة التأكيد بعد انقطاع تعيد المرجع الأول ولا تُرحّل مرتين (BR-21).
      </div>
    </Card>
  );
}

function CreateClientModal({ open, onClose, onIssued }: { open: boolean; onClose: () => void; onIssued: (r: ApiClientIssued) => void }) {
  const qc = useQueryClient();
  const [name, setName] = useState("");
  const [notes, setNotes] = useState("");
  const [scopes, setScopes] = useState<string[]>(["batches.read", "batches.ack"]);
  const [expires, setExpires] = useState<number | null>(365);
  const reset = () => { setName(""); setNotes(""); setScopes(["batches.read", "batches.ack"]); setExpires(365); };
  const create = useAction({
    run: () => clientsApi.create({ name: name.trim(), notes: notes.trim(), scopes, expiresInDays: expires }),
    failure: "تعذر إنشاء العميل",
    onSuccess: (r) => {
      void qc.invalidateQueries({ queryKey: ["integration", "clients"] });
      reset();
      onIssued(r);
    },
  });
  const toggle = (s: string) => setScopes((cur) => (cur.includes(s) ? cur.filter((x) => x !== s) : [...cur, s]));
  return (
    <FormModal open={open} onClose={onClose} title="عميل API جديد" submitLabel="إصدار المفتاح"
      submitIcon={<KeyRound className="size-4" />} submitting={create.isPending} canSubmit={!(name.trim().length < 3 || scopes.length === 0)} onSubmit={() => create.mutate()}>
      <div className="space-y-4">
        <Field label="اسم العميل" required hint="يظهر في سجل الدفعات عند تأكيده ترحيلها">
          <TextInput value={name} onChange={(e) => setName(e.target.value)} maxLength={100} placeholder="مثل: ERP الإدارة المالية" autoFocus />
        </Field>
        <div>
          <p className="mb-1.5 text-sm font-medium text-fg">النطاقات <span className="text-danger">*</span></p>
          <div className="grid grid-cols-1 gap-2 sm:grid-cols-2">
            {Object.entries(scopeInfo).map(([key, s]) => {
              const on = scopes.includes(key);
              return (
                <button key={key} type="button" onClick={() => toggle(key)} aria-pressed={on}
                  className={`flex items-start gap-2.5 rounded-lg p-3 text-start ring-1 transition ${on ? "bg-primary-soft ring-primary" : "bg-surface ring-line hover:ring-line-strong"}`}>
                  <span className={`mt-0.5 grid size-4 shrink-0 place-items-center rounded ${on ? "bg-primary text-primary-fg" : "ring-1 ring-line-strong"}`}>
                    {on && <Check className="size-3" />}
                  </span>
                  <span>
                    <b className="block text-sm text-fg">{s.label}</b>
                    <span className="text-xs text-muted">{s.description}</span>
                  </span>
                </button>
              );
            })}
          </div>
        </div>
        <div>
          <p className="mb-1.5 text-sm font-medium text-fg">مدة الصلاحية</p>
          <Segmented full aria-label="مدة الصلاحية" value={expires === null ? "none" : String(expires)}
            onChange={(v) => setExpires(v === "none" ? null : Number(v))}
            options={expiries.map((x) => ({ value: x.days === null ? "none" : String(x.days), label: x.label }))} />
        </div>
        <Field label="ملاحظات" hint="الجهة المسؤولة، أو عنوان الخادم الذي سيستخدمه">
          <TextArea value={notes} onChange={(e) => setNotes(e.target.value)} maxLength={300} rows={2} />
        </Field>
      </div>
    </FormModal>
  );
}

function RotateModal({ client, onClose, onIssued }: { client: ApiClientView | null; onClose: () => void; onIssued: (r: ApiClientIssued) => void }) {
  const qc = useQueryClient();
  const rotate = useAction({
    run: () => clientsApi.rotate(client!.id),
    failure: "تعذر تدوير المفتاح",
    onSuccess: (r) => {
      void qc.invalidateQueries({ queryKey: ["integration", "clients"] });
      onIssued(r);
    },
  });
  return (
    <FormModal open={!!client} onClose={onClose} title={`تدوير مفتاح ${client?.name ?? ""}`} submitLabel="إصدار مفتاح جديد"
      submitIcon={<RotateCcw className="size-4" />} submitting={rotate.isPending} onSubmit={() => rotate.mutate()}>
      <p className="flex gap-2.5 rounded-lg bg-warning-soft p-3 text-sm leading-6 text-warning">
        <ShieldAlert className="mt-0.5 size-4 shrink-0" />
        يتوقف المفتاح الحالي <b className="font-mono" dir="ltr">srk_{client?.keyPrefix}_…</b> فوراً، ويتعطل ربط ERP حتى يُحدَّث بالمفتاح الجديد. النطاقات ومدة الصلاحية تبقى كما هي.
      </p>
    </FormModal>
  );
}

function RevokeModal({ client, onClose }: { client: ApiClientView | null; onClose: () => void }) {
  const qc = useQueryClient();
  const [reason, setReason] = useState("");
  const revoke = useAction({
    run: () => clientsApi.revoke(client!.id, reason.trim()),
    success: () => ["أُلغي العميل", `${client!.name}: لن يُقبل مفتاحه بعد الآن`],
    failure: "تعذر الإلغاء",
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: ["integration", "clients"] });
      setReason("");
      onClose();
    },
  });
  return (
    <FormModal open={!!client} onClose={onClose} title={`إلغاء ${client?.name ?? ""}`} submitLabel="إلغاء نهائي"
      submitIcon={<Ban className="size-4" />} submitting={revoke.isPending} canSubmit={!!reason.trim()} onSubmit={() => revoke.mutate()} danger cancelLabel="تراجع">
      <p className="mb-3 text-sm text-muted">الإلغاء نهائي: يُرفض المفتاح فوراً ولا يمكن إعادة تفعيله. إن احتجت الربط لاحقاً أنشئ عميلاً جديداً.</p>
      <Field label="السبب" required hint="يُحفظ في سجل التدقيق">
        <TextArea value={reason} onChange={(e) => setReason(e.target.value)} maxLength={300} rows={2} placeholder="مثل: استبدال نظام ERP، أو تسرّب المفتاح" />
      </Field>
    </FormModal>
  );
}

/** المفتاح كاملاً يُعرض هنا مرة واحدة فقط، مع مثال طلب جاهز للنسخ. */
function KeyModal({ issued, onClose }: { issued: ApiClientIssued | null; onClose: () => void }) {
  const [copied, setCopied] = useState<"key" | "curl" | null>(null);
  const curl = issued ? `curl -H "X-Api-Key: ${issued.key}" ${baseUrl()}/ping` : "";
  const copy = (what: "key" | "curl", text: string) => {
    void navigator.clipboard?.writeText(text).then(() => { setCopied(what); setTimeout(() => setCopied(null), 1800); });
  };
  return (
    <Modal open={!!issued} onClose={onClose} title={`مفتاح ${issued?.name ?? ""}`} size="lg"
      footer={<Button variant="primary" icon={<Check className="size-4" />} onClick={onClose}>نسخته وحفظته</Button>}>
      <p className="flex gap-2.5 rounded-lg bg-warning-soft p-3 text-sm leading-6 text-warning">
        <ShieldAlert className="mt-0.5 size-4 shrink-0" />
        انسخ المفتاح الآن واحفظه في إعدادات ERP. لن يظهر مرة أخرى: المنصة لا تحفظ إلا بصمته، وإن فُقد فدوّر المفتاح.
      </p>
      <p className="mb-1 mt-4 text-sm font-medium text-fg">المفتاح</p>
      <div className="flex gap-2">
        <code className="min-w-0 flex-1 break-all rounded-md bg-surface-alt px-3 py-2.5 font-mono text-sm text-fg ring-1 ring-line" dir="ltr">{issued?.key}</code>
        <Button icon={copied === "key" ? <Check className="size-4" /> : <Copy className="size-4" />} onClick={() => issued && copy("key", issued.key)}>
          {copied === "key" ? "نُسخ" : "نسخ"}
        </Button>
      </div>
      <p className="mb-1 mt-4 text-sm font-medium text-fg">جرّبه</p>
      <div className="flex gap-2">
        <code className="min-w-0 flex-1 break-all rounded-md bg-surface-alt px-3 py-2.5 font-mono text-xs text-muted ring-1 ring-line" dir="ltr">{curl}</code>
        <Button size="sm" icon={copied === "curl" ? <Check className="size-3.5" /> : <Copy className="size-3.5" />} onClick={() => copy("curl", curl)}>
          {copied === "curl" ? "نُسخ" : "نسخ"}
        </Button>
      </div>
      {issued?.expiresAtUtc && <p className="mt-3 text-xs text-muted">صالح حتى {fmtDateTime(issued.expiresAtUtc, { day: "numeric", month: "long", year: "numeric" })}.</p>}
    </Modal>
  );
}
