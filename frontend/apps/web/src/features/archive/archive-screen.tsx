import { useRef, useState } from "react";
import { useAction } from "../../lib/use-action";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Archive, Clock, Download, FilePlus2, FileText, History, Lock, Paperclip, ShieldAlert, Unlock, Upload } from "lucide-react";
import { can, errorMessage, Permissions } from "@smartrep/shared";
import { useAuth } from "../../lib/auth";
import { FormModal } from "../../components/ui/form-modal";
import { Button } from "../../components/ui/button";
import { Card, StatCard } from "../../components/ui/card";
import { DataTable, type Column } from "../../components/ui/data-table";
import { Badge, Field, SelectInput, TextArea, TextInput } from "../../components/ui/fields";
import { Drawer } from "../../components/ui/overlay";
import { PageHeader } from "../../components/ui/page-header";
import { ListSearch } from "../../components/ui/list-tools";
import { FilterMenu } from "../../components/ui/popover";
import { Segmented } from "../../components/ui/segmented";
import { useListState } from "../../lib/use-list-state";
import { toast } from "../../components/ui/toast";
import { confirmAction } from "../../components/ui/confirm";
import { Shortcuts, useShortcut } from "../../workspace/shortcuts";
import { createScreenRequest } from "../../workspace/screen-request";
import { archiveApi, docTypeOf, docTypes, formatDate, formatDateTime, formatSize, type ArchiveDetail, type ArchiveItem, type DocType } from "./archive-api";

// ============================================================================
// الأرشيف المركزي: الذاكرة الرسمية للشركة.
// القاعدة الذهبية الظاهرة في كل الواجهة: لا حذف إطلاقاً، وكل تغيير نسخة جديدة موثقة.
// ============================================================================

// طلبات من خارج الشاشة: فتح مستند بعينه (من النشاط الحديث) أو بدء أرشفة جديدة (من لوحة الأوامر)
const recordRequest = createScreenRequest<string>("open-record");
const newRecordRequest = createScreenRequest<true>("new-record");
export const requestRecord = recordRequest.request;
export const requestNewRecord = () => newRecordRequest.request(true);

export function ArchiveScreen() {
  const { user } = useAuth();
  const queryClient = useQueryClient();
  const canManage = can(user, Permissions.archive.manage);

  const list = useListState({ status: "", type: "" }, 15);
  const { page, filters: f, query } = list;
  const [openId, setOpenId] = useState<string | null>(null);
  const [creating, setCreating] = useState(false);

  useShortcut(Shortcuts.new, () => setCreating(true), { enabled: canManage });
  recordRequest.useHandler(setOpenId);
  newRecordRequest.useHandler(() => canManage && setCreating(true));

  const stats = useQuery({ queryKey: ["archive", "stats"], queryFn: archiveApi.stats });
  const result = useQuery({
    queryKey: ["archive", "list", page, query, f.status, f.type],
    queryFn: () => archiveApi.list({ page, search: query, status: f.status, type: f.type }),
    placeholderData: (prev) => prev,
  });

  const refresh = () => queryClient.invalidateQueries({ queryKey: ["archive"] });

  const columns: Column<ArchiveItem>[] = [
    {
      key: "title", header: "المستند", value: (r) => r.title,
      render: (r) => (
        <div className="flex items-center gap-3">
          <span className="grid size-9 shrink-0 place-items-center rounded-lg bg-surface-alt text-muted"><FileText className="size-4" /></span>
          <div className="min-w-0">
            <p className="truncate font-semibold">{r.title}</p>
            <p className="text-xs text-faint">
              <span dir="ltr" className="whitespace-nowrap font-mono">{r.referenceNumber}</span>
              <span className="mx-1">·</span>v{r.currentVersion}
              {r.attachmentsCount > 0 && <span className="ms-1.5 inline-flex items-center gap-0.5"><Paperclip className="size-3" />{r.attachmentsCount}</span>}
            </p>
          </div>
        </div>
      ),
    },
    { key: "type", header: "النوع", value: (r) => docTypeOf(r.documentType).label, render: (r) => <Badge tone={docTypeOf(r.documentType).tone}>{docTypeOf(r.documentType).label}</Badge> },
    { key: "by", header: "بواسطة", value: (r) => r.createdByName, hidden: true, render: (r) => r.createdByName },
    { key: "updated", header: "آخر تحديث", value: (r) => r.modifiedAtUtc ?? r.createdAtUtc, render: (r) => <span className="text-sm text-muted">{formatDate(r.modifiedAtUtc ?? r.createdAtUtc)}</span> },
    {
      key: "status", header: "الحالة", value: (r) => (r.status === "Locked" ? "مقفل" : "مفتوح"),
      render: (r) => r.status === "Locked"
        ? <Badge tone="red" dot><Lock className="size-3" /> مقفل</Badge>
        : <Badge tone="green" dot>مفتوح</Badge>,
    },
  ];

  return (
    <section className="space-y-5">
      <PageHeader
        title="الأرشيف المركزي"
        breadcrumb={["الأرشيف", "الأرشيف المركزي"]}
        subtitle="كل تعديل نسخة جديدة لا تُحذف أبداً، والمستند المقفل للقراءة فقط"
        icon={<Archive className="size-5" />}
        actions={canManage && <Button variant="primary" icon={<FilePlus2 className="size-4" />} onClick={() => setCreating(true)} title="F2">أرشفة مستند</Button>}
      />

      <div className="grid grid-cols-2 gap-3 lg:grid-cols-3">
        <StatCard label="المستندات" value={stats.data?.total ?? "—"} hint={`${stats.data?.versions ?? 0} نسخة محفوظة`} icon={<Archive className="size-5" />} />
        <StatCard label="مقفلة" value={stats.data?.locked ?? "—"} hint="قراءة فقط" icon={<Lock className="size-5" />} tone="danger" onClick={() => list.set("status", "Locked")} />
        <StatCard label="طلبات تعديل معلقة" value={stats.data?.pendingRequests ?? "—"} hint="بانتظار مراجعة شخص آخر" icon={<Clock className="size-5" />} tone="warning" />
      </div>

      <DataTable
        columns={columns}
        rows={result.data?.items}
        rowKey={(r) => r.id}
        total={result.data?.totalCount}
        page={page}
        pageSize={list.pageSize}
        onPageChange={list.setPage}
        isLoading={result.isPending}
        error={result.error ? errorMessage(result.error) : null}
        onRowOpen={(r) => setOpenId(r.id)}
        emptyText="لا توجد مستندات مطابقة."
        exportName="archive"
        quickSearch={false}
        filters={<>
          <ListSearch list={list} placeholder="العنوان أو رقم المرجع…" />
          <Segmented aria-label="حالة المستند" value={f.status} onChange={(v) => list.set("status", v)}
            options={[{ value: "", label: "الكل" }, { value: "Open", label: "مفتوح" }, { value: "Locked", label: "مقفل" }]} />
          <FilterMenu active={list.activeCount(["type"])} onClear={() => list.reset(["type"])}>
            <Field label="نوع المستند">
              <SelectInput value={f.type} onChange={(e) => list.set("type", e.target.value)} placeholder="كل الأنواع" options={docTypes.map((d) => ({ value: d.value, label: d.label }))} />
            </Field>
          </FilterMenu>
        </>}
      />

      <CreateRecordModal open={creating} onClose={() => setCreating(false)} onCreated={(id) => { void refresh(); setOpenId(id); }} />
      <RecordDrawer id={openId} onClose={() => setOpenId(null)} onChanged={refresh} />
    </section>
  );
}

// ---------------------------------------------------------------------------

function CreateRecordModal({ open, onClose, onCreated }: { open: boolean; onClose: () => void; onCreated: (id: string) => void }) {
  const [title, setTitle] = useState("");
  const [reference, setReference] = useState("");
  const [type, setType] = useState<DocType>("Contract");
  const [description, setDescription] = useState("");

  const create = useAction({
    run: () => archiveApi.create({ title: title.trim(), referenceNumber: reference.trim(), documentType: type, description: description.trim() || undefined }),
    success: () => ["أُرشف المستند", "النسخة v1 أُنشئت. أرفق الملفات ثم اعتمده وأقفله."],
    failure: "تعذرت الأرشفة",
    onSuccess: (id) => {
      setTitle("");
      setReference("");
      setDescription("");
      onClose();
      onCreated(id);
    },
  });

  return (
    <FormModal open={open} onClose={onClose} title="أرشفة مستند جديد" submitLabel="أرشفة"
      submitting={create.isPending} canSubmit={!!title.trim() && !!reference.trim()} onSubmit={() => create.mutate()}>
      <div className="space-y-4">
        <Field label="عنوان المستند" required><TextInput value={title} onChange={(e) => setTitle(e.target.value)} maxLength={200} autoFocus /></Field>
        <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
          <Field label="النوع"><SelectInput value={type} onChange={(e) => setType(e.target.value as DocType)} options={docTypes.map((d) => ({ value: d.value, label: d.label }))} /></Field>
          <Field label="رقم المرجع" required hint="رقم العقد أو الفاتورة الأصلي"><TextInput value={reference} onChange={(e) => setReference(e.target.value)} dir="ltr" maxLength={60} /></Field>
        </div>
        <Field label="وصف (اختياري)"><TextArea value={description} onChange={(e) => setDescription(e.target.value)} maxLength={1000} /></Field>
      </div>
    </FormModal>
  );
}

// ---------------------------------------------------------------------------

function RecordDrawer({ id, onClose, onChanged }: { id: string | null; onClose: () => void; onChanged: () => void }) {
  const { user } = useAuth();
  const queryClient = useQueryClient();
  const fileInput = useRef<HTMLInputElement>(null);
  const [dialog, setDialog] = useState<"request" | "override" | null>(null);

  const detail = useQuery({ queryKey: ["archive", "detail", id], queryFn: () => archiveApi.detail(id!), enabled: !!id });
  const record = detail.data;

  const done = async (message: string) => {
    toast.success(message);
    await queryClient.invalidateQueries({ queryKey: ["archive"] });
    onChanged();
  };

  const attach = useMutation({
    mutationFn: (files: File[]) => archiveApi.attach(id!, files),
    onSuccess: () => done("أُرفقت الملفات وأُنشئت نسخة جديدة"),
    onError: (e) => toast.error("رُفض الإرفاق", e instanceof Error ? e.message : errorMessage(e)),
  });
  const lock = useAction({
    run: () => archiveApi.lock(id!),
    failure: "تعذر القفل",
    onSuccess: () => { done("اعتُمد المستند وأُقفل نهائياً"); },
  });

  const canManage = can(user, Permissions.archive.manage);
  const canOverride = can(user, Permissions.archive.override);
  const locked = record?.status === "Locked";

  return (
    <Drawer
      open={!!id}
      onClose={onClose}
      title={record?.title ?? "…"}
      subtitle={record && (
        <span className="flex flex-wrap items-center gap-2">
          <Badge tone={docTypeOf(record.documentType).tone}>{docTypeOf(record.documentType).label}</Badge>
          <span className="whitespace-nowrap font-mono" dir="ltr">{record.referenceNumber}</span>
          <span>· الإصدار v{record.currentVersion}</span>
        </span>
      )}
      footer={record && (
        <>
          {!locked && canManage && (
            <>
              <input ref={fileInput} type="file" multiple hidden accept=".pdf,.png,.jpg,.jpeg,.webp,.mp4"
                onChange={(e) => { const files = Array.from(e.target.files ?? []); if (files.length) attach.mutate(files); e.target.value = ""; }} />
              <Button icon={<Upload className="size-4" />} loading={attach.isPending} onClick={() => fileInput.current?.click()}>إرفاق ملفات</Button>
              <Button variant="primary" icon={<Lock className="size-4" />} loading={lock.isPending}
                onClick={async () => (await confirmAction({ title: "اعتماد المستند وقفله", message: "بعد القفل لا يُعدَّل إلا بطلب تعديل يراجعه شخص آخر، وتبقى كل نسخه محفوظة.", confirmLabel: "اعتماد وقفل" })) && lock.mutate()}>
                اعتماد وقفل
              </Button>
            </>
          )}
          {locked && canManage && !record.pendingRequest && (
            <Button variant="primary" icon={<FileText className="size-4" />} onClick={() => setDialog("request")}>طلب تعديل</Button>
          )}
          {locked && canOverride && (
            <Button variant="danger" icon={<ShieldAlert className="size-4" />} onClick={() => setDialog("override")}>تجاوز القفل</Button>
          )}
        </>
      )}
    >
      {!record ? (
        <p className="text-sm text-faint">جارٍ التحميل…</p>
      ) : (
        <div className="space-y-6">
          {locked ? (
            <div className="flex gap-3 rounded-xl bg-danger-soft p-4 text-sm text-danger">
              <Lock className="mt-0.5 size-4 shrink-0" />
              <p>مستند مقفل (قراءة فقط). التغيير الوحيد المسموح: نسخة جديدة بسبب موثق، عبر طلب تعديل يراجعه شخص آخر أو تجاوز المدير العام.</p>
            </div>
          ) : (
            <div className="flex gap-3 rounded-xl bg-success-soft p-4 text-sm text-success">
              <Unlock className="mt-0.5 size-4 shrink-0" />
              <p>المستند مفتوح: أرفق الملفات المساندة، ثم اعتمده وأقفله ليصبح نهائياً.</p>
            </div>
          )}

          {record.pendingRequest && (
            <div className="rounded-xl bg-warning-soft p-4 text-sm">
              <p className="font-semibold text-warning">طلب تعديل بانتظار المراجعة</p>
              <p className="mt-1 text-fg">{record.pendingRequest.reason} — {record.pendingRequest.proposedChange}</p>
              <p className="mt-1 text-xs text-muted">قدّمه {record.pendingRequest.requestedByName} · {formatDateTime(record.pendingRequest.requestedAtUtc)}</p>
            </div>
          )}

          {record.description && <p className="text-sm leading-7 text-muted">{record.description}</p>}

          <section>
            <h3 className="mb-3 flex items-center gap-2 text-sm font-bold"><Paperclip className="size-4" /> المرفقات ({record.attachments.length})</h3>
            {record.attachments.length === 0 ? (
              <p className="rounded-xl border border-dashed border-line p-4 text-center text-sm text-faint">لا توجد مرفقات. المسموح: PDF، صور، فيديو (حتى 10MB للملف).</p>
            ) : (
              <ul className="space-y-2">
                {record.attachments.map((a) => (
                  <li key={a.id} className="flex items-center gap-3 rounded-xl bg-surface-alt p-3">
                    <span className="grid size-9 place-items-center rounded-lg bg-surface text-primary"><FileText className="size-4" /></span>
                    <div className="min-w-0 flex-1">
                      <p className="truncate text-sm font-medium">{a.fileName}</p>
                      <p className="text-xs text-faint">{formatSize(a.sizeBytes)} · v{a.addedInVersion} · {a.uploadedByName}</p>
                      <p className="truncate font-mono text-[10px] text-faint" dir="ltr" title="بصمة SHA-256 لكشف أي تلاعب بالملف">SHA-256: {a.sha256}</p>
                    </div>
                    <Button size="sm" variant="ghost" icon={<Download className="size-4" />} aria-label={`تنزيل ${a.fileName}`}
                      onClick={() => archiveApi.download(record.id, a).catch((e: Error) => toast.error(e.message))} />
                  </li>
                ))}
              </ul>
            )}
          </section>

          <section>
            <h3 className="mb-3 flex items-center gap-2 text-sm font-bold"><History className="size-4" /> سجل الإصدارات ({record.versions.length})</h3>
            <ol className="relative space-y-3 border-s-2 border-line ps-5">
              {record.versions.map((v) => (
                <li key={v.version} className="relative">
                  <span className={`absolute -start-[27px] top-1.5 size-3 rounded-full ring-4 ring-surface ${v.isOverride ? "bg-danger" : v.version === record.currentVersion ? "bg-primary" : "bg-line-strong"}`} />
                  <div className={`rounded-xl p-3 ${v.version === record.currentVersion ? "bg-primary-soft" : "bg-surface-alt"}`}>
                    <div className="flex items-center justify-between gap-2">
                      <span className="flex items-center gap-2 font-mono text-sm font-bold">
                        v{v.version}
                        {v.isOverride && <Badge tone="red">تجاوز</Badge>}
                        {v.status === "Locked" && <Lock className="size-3 text-faint" />}
                      </span>
                      <span className="text-xs text-faint">{formatDateTime(v.atUtc)}</span>
                    </div>
                    <p className="mt-1 text-sm">{v.reason}</p>
                    <p className="mt-0.5 text-xs text-muted">بواسطة {v.byName}</p>
                  </div>
                </li>
              ))}
            </ol>
          </section>
        </div>
      )}

      {record && <RequestEditModal record={record} open={dialog === "request"} onClose={() => setDialog(null)} onDone={() => done("أُرسل طلب التعديل للمراجعة")} />}
      {record && <OverrideModal record={record} open={dialog === "override"} onClose={() => setDialog(null)} onDone={() => done("نُفّذ التجاوز وأُنشئت نسخة جديدة موثقة")} />}
    </Drawer>
  );
}

function RequestEditModal({ record, open, onClose, onDone }: { record: ArchiveDetail; open: boolean; onClose: () => void; onDone: () => void }) {
  const [reason, setReason] = useState("");
  const [change, setChange] = useState("");
  const [newTitle, setNewTitle] = useState("");
  const submit = useAction({
    run: () => archiveApi.requestEdit(record.id, { reason: reason.trim(), proposedChange: change.trim(), proposedTitle: newTitle.trim() || undefined }),
    failure: "تعذر إرسال الطلب",
    onSuccess: () => {
      setReason("");
      setChange("");
      setNewTitle("");
      onClose();
      onDone();
    },
  });
  return (
    <FormModal open={open} onClose={onClose} title="طلب تعديل مستند مقفل" submitLabel="إرسال الطلب"
      submitting={submit.isPending} canSubmit={!!reason.trim() && !!change.trim()} onSubmit={() => submit.mutate()}>
      <div className="space-y-4">
        <p className="text-sm text-muted">يراجعه مدير المبيعات أو المدير العام (لا يجوز أن تراجع طلبك بنفسك). عند الاعتماد تُنشأ نسخة جديدة وتبقى السابقة محفوظة.</p>
        <Field label="سبب التعديل" required><TextArea value={reason} onChange={(e) => setReason(e.target.value)} rows={2} maxLength={500} /></Field>
        <Field label="التعديل المقترح" required><TextArea value={change} onChange={(e) => setChange(e.target.value)} rows={3} maxLength={1000} /></Field>
        <Field label="عنوان جديد (اختياري)"><TextInput value={newTitle} onChange={(e) => setNewTitle(e.target.value)} placeholder={record.title} maxLength={200} /></Field>
      </div>
    </FormModal>
  );
}

function OverrideModal({ record, open, onClose, onDone }: { record: ArchiveDetail; open: boolean; onClose: () => void; onDone: () => void }) {
  const [reason, setReason] = useState("");
  const [impact, setImpact] = useState("");
  const [newTitle, setNewTitle] = useState("");
  const submit = useAction({
    run: () => archiveApi.override(record.id, { reason: reason.trim(), impact: impact.trim(), newTitle: newTitle.trim() || undefined }),
    failure: "رُفض التجاوز",
    onSuccess: () => {
      setReason("");
      setImpact("");
      setNewTitle("");
      onClose();
      onDone();
    },
  });
  return (
    <FormModal open={open} onClose={onClose} title="تجاوز قفل الأرشيف — المدير العام" submitLabel="تنفيذ التجاوز"
      submitting={submit.isPending} canSubmit={!(reason.trim().length < 10 || !impact.trim())} onSubmit={() => submit.mutate()} danger>
      <div className="space-y-4">
        <div className="flex gap-3 rounded-xl bg-danger-soft p-4 text-sm text-danger">
          <ShieldAlert className="mt-0.5 size-4 shrink-0" />
          <p>إجراء موثق بالكامل: تُنشأ نسخة جديدة بعلامة «تجاوز»، وتبقى كل النسخ السابقة كما هي، ويُسجَّل في سجل التدقيق. الحذف غير متاح إطلاقاً.</p>
        </div>
        <Field label="سبب التجاوز" required hint="10 أحرف على الأقل: القرار المؤسسي أو الاستثناء المبرر"><TextArea value={reason} onChange={(e) => setReason(e.target.value)} rows={3} /></Field>
        <Field label="أثر التغيير" required><TextArea value={impact} onChange={(e) => setImpact(e.target.value)} rows={2} placeholder="ما الذي يتغير ولماذا هو آمن؟" /></Field>
        <Field label="عنوان جديد (اختياري)"><TextInput value={newTitle} onChange={(e) => setNewTitle(e.target.value)} placeholder={record.title} /></Field>
      </div>
    </FormModal>
  );
}

// ---------------------------------------------------------------------------

/** طلبات تعديل الأرشيف: المراجع يرى زري الاعتماد والرفض فقط إن كان الطلب ليس طلبه (BR-02). */
export function ArchiveRequestsScreen() {
  const queryClient = useQueryClient();
  const [status, setStatus] = useState("Pending");
  const [note, setNote] = useState<Record<string, string>>({});
  const requests = useQuery({ queryKey: ["archive", "requests", status], queryFn: () => archiveApi.requests(status) });

  const review = useMutation({
    mutationFn: ({ id, approve }: { id: string; approve: boolean }) => archiveApi.review(id, approve, note[id]),
    onSuccess: async (_, v) => {
      toast.success(v.approve ? "اعتُمد الطلب ونُفّذ كنسخة جديدة" : "رُفض الطلب");
      await queryClient.invalidateQueries({ queryKey: ["archive"] });
    },
    onError: (e) => toast.error("تعذرت المراجعة", errorMessage(e)),
  });

  const statusTone = { Pending: "amber", Approved: "green", Rejected: "red" } as const;
  const statusLabel = { Pending: "بانتظار المراجعة", Approved: "معتمد ومنفذ", Rejected: "مرفوض" } as const;

  return (
    <section className="space-y-5">
      <PageHeader title="طلبات تعديل الأرشيف" breadcrumb={["الأرشيف", "طلبات التعديل"]} subtitle={`${requests.data?.totalCount ?? 0} طلب`} icon={<Clock className="size-5" />}
        actions={<SelectInput value={status} onChange={(e) => setStatus(e.target.value)} placeholder="كل الحالات" className="!w-44"
          options={[{ value: "Pending", label: "بانتظار المراجعة" }, { value: "Approved", label: "معتمدة" }, { value: "Rejected", label: "مرفوضة" }]} />} />

      <div className="grid grid-cols-1 gap-4 lg:grid-cols-2">
        {requests.data?.items.length === 0 && <Card className="lg:col-span-2"><p className="py-8 text-center text-sm text-faint">لا توجد طلبات.</p></Card>}
        {requests.data?.items.map((r) => (
          <Card key={r.id} className="space-y-3">
            <div className="flex items-start justify-between gap-3">
              <div>
                <p className="font-bold">{r.recordTitle}</p>
                <p className="text-xs text-muted">قدّمه {r.requestedByName} · {formatDateTime(r.requestedAtUtc)}</p>
              </div>
              <Badge tone={statusTone[r.status]}>{statusLabel[r.status]}</Badge>
            </div>
            <div className="space-y-2 text-sm">
              <p><span className="text-muted">السبب: </span>{r.reason}</p>
              <p><span className="text-muted">التعديل المقترح: </span>{r.proposedChange}</p>
              {r.proposedTitle && <p><span className="text-muted">العنوان الجديد: </span>{r.proposedTitle}</p>}
              {r.reviewedByName && <p className="text-xs text-muted">راجعه {r.reviewedByName}{r.reviewNote ? ` — ${r.reviewNote}` : ""}</p>}
            </div>
            {r.canReview && (
              <div className="space-y-2 border-t border-line pt-3">
                <TextInput placeholder="ملاحظة المراجعة (اختياري)" value={note[r.id] ?? ""} onChange={(e) => setNote((n) => ({ ...n, [r.id]: e.target.value }))} />
                <div className="flex justify-end gap-2">
                  <Button variant="danger" size="sm" onClick={() => review.mutate({ id: r.id, approve: false })}>رفض</Button>
                  <Button variant="primary" size="sm" onClick={() => review.mutate({ id: r.id, approve: true })}>اعتماد وتنفيذ</Button>
                </div>
              </div>
            )}
            {r.status === "Pending" && !r.canReview && <p className="text-xs text-faint">لا يمكنك مراجعة هذا الطلب (إما أنك مقدّمه أو لا تملك صلاحية المراجعة).</p>}
          </Card>
        ))}
      </div>
    </section>
  );
}
