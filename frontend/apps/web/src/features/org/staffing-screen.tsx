import { useState, type DragEvent } from "react";
import { useAction } from "../../lib/use-action";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { AlertTriangle, ArrowLeftRight, Crown, GripVertical, History, MapPin, Store, UserMinus, UserRoundCog, Users } from "lucide-react";
import { errorMessage } from "@smartrep/shared";
import { api } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { fmtDateTime, fmtNumber, fmtRelative } from "../../lib/format";
import { FormModal } from "../../components/ui/form-modal";
import { Button } from "../../components/ui/button";
import { Card } from "../../components/ui/card";
import { Badge, Field, SelectInput, TextInput } from "../../components/ui/fields";
import { Drawer } from "../../components/ui/overlay";
import { PageHeader } from "../../components/ui/page-header";
import { Skeleton, stagger } from "../../components/ui/motion";
import { staffingApi, type StaffMember, type StaffTeam, type StaffingBoard } from "../admin/identity-api";

interface Branch { id: string; name: string }

type Pending =
  | { kind: "rep"; rep: StaffMember; from: string | null; to: StaffTeam | null }
  | { kind: "supervisor"; team: StaffTeam; supervisorId: string | null; supervisorName: string | null };

/**
 * توزيع المناديب على المشرفين (FR-01: «إسناد المشرفين») — قرار مدير المبيعات لفرعه.
 * لوحة بأعمدة الفرق: يُسحب المندوب إلى فريق آخر (أو يُختار له من القائمة)، ويُكلَّف لكل فريق مشرف من مشرفي الفرع.
 * عند الحفظ تنتقل مع المندوب عملاؤه وخططه المفتوحة وطلباته المعلّقة وسيارته لمشرفه الجديد، ويتجدد نطاقه فوراً.
 */
export function StaffingScreen() {
  const { user } = useAuth();
  const queryClient = useQueryClient();
  const [branchId, setBranchId] = useState<string | undefined>(undefined);
  const [dragging, setDragging] = useState<{ rep: StaffMember; from: string | null } | null>(null);
  const [over, setOver] = useState<string | null>(null);
  const [pending, setPending] = useState<Pending | null>(null);
  const [historyOpen, setHistoryOpen] = useState(false);

  const isCompany = user?.scopeLevel === "Company";
  const branches = useQuery({ queryKey: ["org", "branches", "all"], queryFn: () => api.get<{ items: Branch[] }>("/api/v1/org/branches?pageSize=100"), enabled: isCompany });
  const board = useQuery({ queryKey: ["staffing", "board", branchId], queryFn: () => staffingApi.board(branchId) });
  const b = board.data;

  const refresh = () => {
    void queryClient.invalidateQueries({ queryKey: ["staffing"] });
    void queryClient.invalidateQueries({ queryKey: ["org", "teams"] });
  };

  const drop = (team: StaffTeam | null) => (e: DragEvent) => {
    e.preventDefault();
    setOver(null);
    if (!dragging || dragging.from === (team?.id ?? null)) return;
    setPending({ kind: "rep", rep: dragging.rep, from: dragging.from, to: team });
    setDragging(null);
  };

  const allowDrop = (key: string) => (e: DragEvent) => {
    if (!dragging) return;
    e.preventDefault();
    setOver(key);
  };

  const totalReps = (b?.teams.reduce((s, t) => s + t.reps.length, 0) ?? 0) + (b?.unassignedReps.length ?? 0);
  const totalCustomers = (b?.teams.reduce((s, t) => s + t.customers, 0) ?? 0) + (b?.unassignedReps.reduce((s, r) => s + r.customers, 0) ?? 0);
  const avgPerRep = totalReps ? totalCustomers / totalReps : 0;

  return (
    <section className="space-y-5">
      <PageHeader title="توزيع الفرق والمشرفين" breadcrumb={["الهيكل التنظيمي", "توزيع الفرق"]} icon={<UserRoundCog className="size-5" />}
        subtitle={b ? `${b.branchName} · ${b.teams.length} فريق · ${totalReps} مندوب · ${fmtNumber(totalCustomers, 0)} عميل` : "…"}
        actions={(
          <>
            {isCompany && (
              <SelectInput value={branchId ?? b?.branchId ?? ""} onChange={(e) => setBranchId(e.target.value)} className="!w-44"
                options={(branches.data?.items ?? []).map((x) => ({ value: x.id, label: x.name }))} />
            )}
            <Button icon={<History className="size-4" />} onClick={() => setHistoryOpen(true)}>سجل التنقلات</Button>
          </>
        )} />

      <p className="rounded-xl bg-info-soft p-3 text-sm text-info">
        اسحب المندوب إلى فريق آخر أو استخدم «نقل» على بطاقته. ينتقل معه عملاؤه وخطط سيره المفتوحة وأهدافه الجارية وطلباته المعلّقة وسيارته،
        وتبقى مستنداته السابقة منسوبة لفريقها وقت العملية. المشرف يقود فريقاً واحداً.
      </p>

      {b?.warnings.map((w) => (
        <p key={w} className="flex items-start gap-2 rounded-lg bg-warning-soft p-3 text-sm text-warning"><AlertTriangle className="mt-0.5 size-4 shrink-0" />{w}</p>
      ))}

      {board.isPending || !b ? (
        <div className="grid grid-cols-1 gap-4 lg:grid-cols-3">{[0, 1, 2].map((i) => <Skeleton key={i} className="h-80 !rounded-2xl" />)}</div>
      ) : board.error ? (
        <p className="rounded-lg bg-danger-soft p-3 text-sm text-danger">{errorMessage(board.error)}</p>
      ) : (
        <div className="grid grid-cols-1 items-start gap-4 lg:grid-cols-2 2xl:grid-cols-3">
          {b.teams.map((team, i) => {
            const load = team.reps.length ? team.customers / team.reps.length : 0;
            return (
              <Card key={team.id} padded={false} style={stagger(i)}
                className={`stagger transition ${over === team.id ? "ring-2 ring-primary" : ""}`}>
                <div onDragOver={allowDrop(team.id)} onDragLeave={() => setOver(null)} onDrop={drop(team)} className="p-4">
                  <header className="flex items-start justify-between gap-3">
                    <div>
                      <h3 className="flex items-center gap-2 text-lg font-bold">{team.name}<span className="font-mono text-xs text-faint">{team.code}</span></h3>
                      {team.territoryName && <p className="flex items-center gap-1 text-xs text-muted"><MapPin className="size-3" />{team.territoryName}</p>}
                    </div>
                    <div className="text-end text-xs text-muted">
                      <p><b className="text-base text-fg tabular-nums">{team.reps.length}</b> مندوب</p>
                      <p><b className="tabular-nums text-fg">{fmtNumber(team.customers, 0)}</b> عميل</p>
                    </div>
                  </header>

                  <div className="mt-3 rounded-xl bg-surface-alt p-3">
                    <p className="mb-1.5 flex items-center gap-1.5 text-xs font-semibold text-muted"><Crown className="size-3.5 text-accent" />المشرف</p>
                    <SelectInput value={team.supervisor?.id ?? ""} placeholder="— بلا مشرف —"
                      onChange={(e) => {
                        const id = e.target.value || null;
                        const s = b.supervisors.find((x) => x.id === id);
                        setPending({ kind: "supervisor", team, supervisorId: id, supervisorName: s?.name ?? null });
                      }}
                      options={b.supervisors.map((s) => ({ value: s.id, label: s.teamId && s.teamId !== team.id ? `${s.name} (يقود ${s.teamName})` : s.name }))} />
                  </div>

                  <div className="mt-3 flex items-center justify-between text-xs text-muted">
                    <span>العبء: {fmtNumber(load, 1)} عميل/مندوب</span>
                    {avgPerRep > 0 && Math.abs(load - avgPerRep) / avgPerRep > 0.25 && team.reps.length > 0 && (
                      <Badge tone={load > avgPerRep ? "amber" : "blue"}>{load > avgPerRep ? "أعلى" : "أقل"} من متوسط الفرع ({fmtNumber(avgPerRep, 1)})</Badge>
                    )}
                  </div>

                  <ul className="mt-2 min-h-24 space-y-2">
                    {team.reps.map((r) => (
                      <RepCard key={r.id} rep={r} teams={b.teams} current={team.id}
                        onDragStart={() => setDragging({ rep: r, from: team.id })} onDragEnd={() => { setDragging(null); setOver(null); }}
                        onMove={(to) => setPending({ kind: "rep", rep: r, from: team.id, to })} />
                    ))}
                    {team.reps.length === 0 && (
                      <li className="grid h-24 place-items-center rounded-xl border-2 border-dashed border-line text-sm text-faint">اسحب مندوباً إلى هنا</li>
                    )}
                  </ul>
                </div>
              </Card>
            );
          })}

          <Card padded={false} className={`transition ${over === "none" ? "ring-2 ring-warning" : ""} ${b.unassignedReps.length === 0 ? "opacity-70" : ""}`}>
            <div onDragOver={allowDrop("none")} onDragLeave={() => setOver(null)} onDrop={drop(null)} className="p-4">
              <h3 className="flex items-center gap-2 text-lg font-bold"><UserMinus className="size-5 text-warning" />بلا فريق</h3>
              <p className="text-xs text-muted">لا يراهم أي مشرف، وتُحال طلباتهم لمدير المبيعات مباشرة.</p>
              <ul className="mt-3 min-h-24 space-y-2">
                {b.unassignedReps.map((r) => (
                  <RepCard key={r.id} rep={r} teams={b.teams} current={null}
                    onDragStart={() => setDragging({ rep: r, from: null })} onDragEnd={() => { setDragging(null); setOver(null); }}
                    onMove={(to) => setPending({ kind: "rep", rep: r, from: null, to })} />
                ))}
                {b.unassignedReps.length === 0 && <li className="grid h-24 place-items-center rounded-xl border-2 border-dashed border-line text-sm text-faint">كل المناديب موزَّعون</li>}
              </ul>
            </div>
          </Card>
        </div>
      )}

      {b && <ConfirmChange pending={pending} board={b} onClose={() => setPending(null)} onDone={() => { setPending(null); refresh(); }} />}
      <HistoryDrawer open={historyOpen} branchId={branchId} onClose={() => setHistoryOpen(false)} />
    </section>
  );
}

function RepCard({ rep, teams, current, onDragStart, onDragEnd, onMove }: {
  rep: StaffMember; teams: StaffTeam[]; current: string | null; onDragStart: () => void; onDragEnd: () => void; onMove: (to: StaffTeam | null) => void;
}) {
  return (
    <li draggable onDragStart={(e) => { e.dataTransfer.effectAllowed = "move"; onDragStart(); }} onDragEnd={onDragEnd}
      className="group flex cursor-grab items-center gap-3 rounded-xl bg-surface p-2.5 ring-1 ring-line transition hover:shadow-card active:cursor-grabbing">
      <GripVertical className="size-4 shrink-0 text-faint" />
      <span className="grid size-9 shrink-0 place-items-center rounded-full bg-primary-soft text-xs font-bold text-primary">
        {rep.name.split(" ").slice(0, 2).map((w) => w[0]).join("")}
      </span>
      <span className="min-w-0 flex-1">
        <b className="block truncate text-sm">{rep.name}</b>
        <span className="flex items-center gap-2 text-[11px] text-muted">
          <span className="flex items-center gap-0.5"><Store className="size-3" />{rep.customers} عميل</span>
          <span>{rep.lastLoginAtUtc ? `آخر دخول ${fmtRelative(rep.lastLoginAtUtc)}` : "لم يدخل بعد"}</span>
        </span>
      </span>
      <select aria-label={`نقل ${rep.name}`} value="" onChange={(e) => {
        const v = e.target.value;
        if (v) onMove(v === "none" ? null : teams.find((t) => t.id === v) ?? null);
      }} className="w-20 rounded-lg bg-surface-alt px-1.5 py-1 text-xs text-muted opacity-70 group-hover:opacity-100">
        <option value="">نقل…</option>
        {teams.filter((t) => t.id !== current).map((t) => <option key={t.id} value={t.id}>{t.name}</option>)}
        {current !== null && <option value="none">بلا فريق</option>}
      </select>
    </li>
  );
}

function ConfirmChange({ pending, board, onClose, onDone }: { pending: Pending | null; board: StaffingBoard; onClose: () => void; onDone: () => void }) {
  const [reason, setReason] = useState("");
  const save = useAction({
    run: () => pending!.kind === "rep"
      ? staffingApi.moveRep(pending!.rep.id, pending!.to?.id ?? null, reason || undefined)
      : staffingApi.setSupervisor(pending!.team.id, pending!.supervisorId, reason || undefined),
    success: () => ["حُفظ التوزيع", pending!.kind === "rep" ? "انتقل المندوب ومعه عملاؤه وخططه المفتوحة؛ تجددت جلسته بنطاقه الجديد." : "تحدّث قائد الفريق؛ تجددت جلسة المشرف بنطاقه الجديد."],
    failure: "تعذر الحفظ",
    onSuccess: () => {
      setReason("");
      onDone();
    },
  });
  if (!pending) return null;
  const fromName = (id: string | null) => (id ? board.teams.find((t) => t.id === id)?.name : null) ?? "بلا فريق";
  const leadingElsewhere = pending.kind === "supervisor" && pending.supervisorId
    ? board.supervisors.find((s) => s.id === pending.supervisorId && s.teamId && s.teamId !== pending.team.id) : undefined;

  return (
    <FormModal open onClose={onClose} title={pending.kind === "rep" ? "نقل مندوب" : "تكليف مشرف"} submitLabel="تأكيد"
      submitIcon={<ArrowLeftRight className="size-4" />} submitting={save.isPending} onSubmit={() => save.mutate()}>
      <div className="space-y-4">
        {pending.kind === "rep" ? (
          <div className="flex items-center justify-center gap-3 rounded-xl bg-surface-alt p-4 text-center">
            <span><span className="block text-xs text-muted">من</span><b>{fromName(pending.from)}</b></span>
            <ArrowLeftRight className="size-5 text-primary" />
            <span><span className="block text-xs text-muted">إلى</span><b>{pending.to?.name ?? "بلا فريق"}</b></span>
          </div>
        ) : (
          <p className="rounded-xl bg-surface-alt p-4 text-sm">
            {pending.supervisorId ? <>تكليف <b>{pending.supervisorName}</b> بقيادة <b>{pending.team.name}</b></> : <>إعفاء <b>{pending.team.name}</b> من مشرفه</>}
            {pending.team.supervisor && pending.team.supervisor.id !== pending.supervisorId && <> — يخرج المشرف الحالي <b>{pending.team.supervisor.name}</b> من الفريق.</>}
          </p>
        )}
        {pending.kind === "rep" && (
          <ul className="space-y-1 text-sm text-muted">
            <li>• <b className="text-fg">{pending.rep.customers}</b> عميل ينتقلون لنطاق {pending.to ? `مشرف ${pending.to.name}` : "مدير المبيعات"}.</li>
            <li>• خطط السير الجارية والقادمة وأهداف الشهر الجاري تنتقل معه، وطلباته المعلّقة تُحال لمشرفه الجديد.</li>
            <li>• فواتيره وتحصيلاته السابقة تبقى منسوبة لفريقه وقتها (صحة التقارير التاريخية).</li>
          </ul>
        )}
        {leadingElsewhere && <p className="flex gap-2 rounded-lg bg-warning-soft p-2.5 text-xs text-warning"><AlertTriangle className="size-3.5" />يقود حالياً «{leadingElsewhere.teamName}»؛ سيبقى ذلك الفريق بلا مشرف حتى تكلّف غيره.</p>}
        <Field label="السبب (يُحفظ في سجل التنقلات)"><TextInput value={reason} onChange={(e) => setReason(e.target.value)} placeholder="مثل: موازنة عبء العملاء" /></Field>
      </div>
    </FormModal>
  );
}

function HistoryDrawer({ open, branchId, onClose }: { open: boolean; branchId?: string; onClose: () => void }) {
  const history = useQuery({ queryKey: ["staffing", "history", branchId], queryFn: () => staffingApi.history(branchId), enabled: open });
  return (
    <Drawer open={open} onClose={onClose} title="سجل التنقلات" subtitle="كل نقل مندوب وتكليف مشرف: من وإلى، ومن قرر، ولماذا">
      {history.isPending ? <Skeleton className="h-40" /> : (history.data ?? []).length === 0 ? (
        <p className="py-10 text-center text-sm text-faint">لا تنقلات مسجلة بعد.</p>
      ) : (
        <ol className="relative space-y-4 border-s-2 border-line ps-5">
          {history.data!.map((c) => (
            <li key={c.id} className="relative">
              <span className={`absolute -start-[1.65rem] top-1 grid size-5 place-items-center rounded-full ${c.kind === "Supervisor" ? "bg-accent text-white" : "bg-primary text-primary-fg"}`}>
                {c.kind === "Supervisor" ? <Crown className="size-3" /> : <Users className="size-3" />}
              </span>
              <p className="text-sm"><b>{c.userName}</b> {c.kind === "Supervisor" ? "(مشرف)" : ""}: {c.fromTeam ?? "بلا فريق"} ← <b>{c.toTeam ?? "بلا فريق"}</b></p>
              <p className="text-xs text-muted">{c.changedByName} · {fmtDateTime(c.atUtc)}{c.reason && ` · «${c.reason}»`}</p>
            </li>
          ))}
        </ol>
      )}
    </Drawer>
  );
}
