import { useEffect, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { ArrowLeft, Check, RotateCcw, Scale, X } from "lucide-react";
import { useAction } from "../../lib/use-action";
import { useCanSeeCost } from "../../lib/auth";
import { Button } from "../../components/ui/button";
import { Card, EmptyState } from "../../components/ui/card";
import { Badge } from "../../components/ui/fields";
import { Drawer, Tabs } from "../../components/ui/overlay";
import { PageHeader } from "../../components/ui/page-header";
import { Skeleton, stagger } from "../../components/ui/motion";
import { askReason } from "../../components/ui/confirm";
import { formatDateTime } from "../archive/archive-api";
import { money } from "../catalog/catalog-api";
import { qty } from "./inventory-api";
import {
  attributionLabels, blockerLabels, claimedLabels, conditionLabels, followUpLabels, openStatuses, parseEvaluation, placeLabels, reasonLabels,
  responsibilityLabels, statementInfo, varianceApi, varianceStatusInfo, type VarianceStatus, type VarianceSummary,
} from "./variance-api";

const tabs: { key: "open" | VarianceStatus; label: string }[] = [
  { key: "open", label: "تنتظر إجراء" },
  { key: "SentToRecount", label: varianceStatusInfo.SentToRecount.label },
  { key: "Settled", label: varianceStatusInfo.Settled.label },
  { key: "AutoSettled", label: varianceStatusInfo.AutoSettled.label },
];

/**
 * فروق الاستلام (F5.11 لما غيّره F5.5): كل فرق واقعة مسجلة لها عهدة ومتابعة وطرف تُسمع إفادته وقرار مستقل. يرى المرسل
 * ما يُطلب رده فيه فيؤكد أو يعترض، والمعتمد يقرر من مركز الاعتمادات، ومن يملك الاعتماد يعيد تنفيذ ما تعذّر. مكان البضاعة
 * وحالتها منفصلان عن المسؤولية، والمسؤولية المالية الشخصية غير محددة في هذه المرحلة.
 */
export function VariancesScreen({ params }: { params?: Record<string, string> }) {
  const [tab, setTab] = useState<"open" | VarianceStatus>("open");
  const [selected, setSelected] = useState<string | null>(params?.id ?? null);
  useEffect(() => { if (params?.id) setSelected(params.id); }, [params?.id]);
  const list = useQuery({ queryKey: ["inventory", "variances", tab], queryFn: () => varianceApi.list(tab === "open" ? undefined : tab) });
  const items = tab === "open" ? (list.data ?? []).filter((v) => openStatuses.includes(v.status)) : list.data ?? [];
  const seeCost = useCanSeeCost();

  return (
    <section className="space-y-5">
      <PageHeader title="فروق الاستلام" breadcrumb={["المخزون", "فروق الاستلام"]} icon={<Scale className="size-5" />}
        subtitle="الفرق يُسجَّل دائماً: يُسمع المرسل، ثم يعتمد معتمد مستقل ليس طرفاً، ثم يُسوّى بحركته مرة واحدة" />
      <Tabs active={tab} onChange={setTab} tabs={tabs} />
      {list.isPending && <Skeleton className="h-48 !rounded-xl" />}
      {list.data && items.length === 0 && <Card><EmptyState icon={<Scale className="size-6" />} title="لا فروق" /></Card>}
      <div className="grid grid-cols-1 gap-3 lg:grid-cols-2">
        {items.map((v: VarianceSummary, i) => (
          <button key={v.id} type="button" style={stagger(i)} onClick={() => setSelected(v.id)}
            className="stagger lift space-y-2 rounded-xl bg-surface p-4 text-start shadow-card ring-1 ring-line">
            <div className="flex items-start justify-between gap-2">
              <div>
                <p className="font-bold">فرق <span dir="ltr" className="whitespace-nowrap font-mono text-xs font-normal text-faint">{v.number}</span></p>
                <p className="flex items-center gap-1 text-sm">{v.fromName} <ArrowLeft className="size-3.5 text-faint" /> {v.toName}</p>
              </div>
              <Badge tone={varianceStatusInfo[v.status].tone} dot>{varianceStatusInfo[v.status].label}</Badge>
            </div>
            <p className="text-xs text-muted">
              التحويل <span dir="ltr" className="font-mono">{v.transferNumber}</span>{v.round > 1 && ` · الجولة ${v.round}`}
              {v.shortage > 0 && <b className="ms-1 text-danger">· نقص {qty(v.shortage)}</b>}
              {v.overage > 0 && <b className="ms-1 text-warning">· زيادة {qty(v.overage)}</b>}
              {seeCost && v.documentValue !== undefined && ` · ${money(v.documentValue)}`}
            </p>
            <p className="text-xs text-muted">
              الإفادة: {statementInfo[v.statementStatus].label}{v.statementDueAtUtc && v.statementStatus === "Requested" && ` حتى ${formatDateTime(v.statementDueAtUtc)}`}
              {" · "}المتابعة: {followUpLabels[v.followUp]}
            </p>
          </button>
        ))}
      </div>
      <VarianceDrawer id={selected} onClose={() => setSelected(null)} />
    </section>
  );
}

function VarianceDrawer({ id, onClose }: { id: string | null; onClose: () => void }) {
  const detail = useQuery({ queryKey: ["inventory", "variances", "detail", id], queryFn: () => varianceApi.get(id!), enabled: !!id });
  const seeCost = useCanSeeCost();
  const statement = useAction({
    run: ({ confirm, note }: { confirm: boolean; note?: string | null }) => varianceApi.statement(id!, confirm, note),
    success: (_, v) => [v.confirm ? "سُجّل تأكيدك" : "سُجّل اعتراضك", "أُحيلت الحالة إلى معتمد مستقل."],
    failure: "تعذر تسجيل الإفادة",
    invalidate: [["inventory"]],
  });
  const retry = useAction({
    run: () => varianceApi.retry(id!),
    success: ["أُعيد التنفيذ", "سُوّيت الحالة بحركتها مرة واحدة."],
    failure: "تعذر التنفيذ",
    invalidate: [["inventory"]],
  });
  const d = detail.data;
  const v = d?.summary;
  const evaluation = parseEvaluation(d?.evaluation);

  return (
    <Drawer open={!!id} onClose={onClose} size="lg" title={v ? `فرق ${v.number}` : "فرق الاستلام"}
      subtitle={v && <Badge tone={varianceStatusInfo[v.status].tone} dot>{varianceStatusInfo[v.status].label}</Badge>}
      footer={d && (d.canSubmitStatement || d.canRetry) && (
        <>
          {d.canSubmitStatement && (
            <>
              <Button variant="danger" icon={<X className="size-4" />} loading={statement.isPending}
                onClick={async () => { const note = await askReason({ title: "الاعتراض على الفرق", message: "يُحال اعتراضك مع الفرق إلى معتمد مستقل.", confirmLabel: "اعتراض", danger: true, label: "سبب الاعتراض" }); if (note) statement.mutate({ confirm: false, note }); }}>
                اعتراض
              </Button>
              <Button variant="primary" icon={<Check className="size-4" />} loading={statement.isPending} onClick={() => statement.mutate({ confirm: true })}>تأكيد الفرق</Button>
            </>
          )}
          {d.canRetry && <Button variant="primary" icon={<RotateCcw className="size-4" />} loading={retry.isPending} onClick={() => retry.mutate()}>إعادة التنفيذ</Button>}
        </>
      )}>
      {detail.isPending && <Skeleton className="h-64" />}
      {d && v && (
        <div className="space-y-5 text-sm">
          <dl className="grid grid-cols-2 gap-x-4 gap-y-2">
            <dt className="text-muted">التحويل</dt><dd><span dir="ltr" className="font-mono">{v.transferNumber}</span>{v.round > 1 && ` · الجولة ${v.round}`}</dd>
            <dt className="text-muted">المرسل ← المستلم</dt><dd>{v.senderName} ← {v.receiverName}</dd>
            <dt className="text-muted">العهدة</dt><dd>{d.custodyHolderName}</dd>
            <dt className="text-muted">المتابعة الآن</dt><dd>{followUpLabels[v.followUp]}</dd>
            <dt className="text-muted">تُسمع إفادة</dt><dd>{d.statementPartyName} <span className="text-xs text-faint">(سماعه لا يحمّله المسؤولية)</span></dd>
            <dt className="text-muted">الإفادة</dt>
            <dd>
              <Badge tone={statementInfo[v.statementStatus].tone}>{statementInfo[v.statementStatus].label}</Badge>
              {v.statementDueAtUtc && v.statementStatus === "Requested" && <span className="ms-1 text-xs text-muted">حتى {formatDateTime(v.statementDueAtUtc)}</span>}
              {d.statementNote && <p className="mt-1 text-xs">«{d.statementNote}»</p>}
            </dd>
            <dt className="text-muted">المسؤولية</dt><dd>{responsibilityLabels[v.responsibilityStatus]}{d.responsibilityNote && ` · ${d.responsibilityNote}`}</dd>
            <dt className="text-muted">المسؤولية المالية الشخصية</dt><dd>غير محددة (قرار لاحق)</dd>
            {d.decidedByName && <><dt className="text-muted">القرار</dt><dd>{d.decidedByName}{d.decidedAtUtc && ` · ${formatDateTime(d.decidedAtUtc)}`}{d.decisionNote && ` · «${d.decisionNote}»`}</dd></>}
            {d.receiveNote && <><dt className="text-muted">ملاحظة المستلم</dt><dd>«{d.receiveNote}»</dd></>}
          </dl>

          {d.failureReason && <p className="rounded-lg bg-danger-soft px-3 py-2 text-danger">تعذّر التنفيذ: {d.failureReason}</p>}

          <div className="overflow-x-auto rounded-xl ring-1 ring-line">
            <table className="w-full text-xs">
              <thead className="bg-surface-alt text-muted">
                <tr>
                  <th className="px-2 py-2 text-start font-medium">الصنف</th>
                  <th className="px-2 py-2 text-start font-medium">المرسل / المبلَّغ</th>
                  <th className="px-2 py-2 text-start font-medium">الفرق</th>
                  <th className="px-2 py-2 text-start font-medium">السبب (ادعاء المستلم)</th>
                  <th className="px-2 py-2 text-start font-medium">مكان البضاعة وحالتها</th>
                  <th className="px-2 py-2 text-start font-medium">المدَّعى عليه</th>
                  <th className="px-2 py-2 text-start font-medium">نسبة الخسارة</th>
                  {seeCost && <th className="px-2 py-2 text-start font-medium">القيمة</th>}
                </tr>
              </thead>
              <tbody className="divide-y divide-line">
                {d.lines.map((l) => (
                  <tr key={l.productId}>
                    <td className="px-2 py-2">{l.productName}</td>
                    <td className="px-2 py-2 font-mono tabular-nums">{qty(l.dispatched)} / {qty(l.reported)}</td>
                    <td className="px-2 py-2 font-semibold">{l.shortage > 0 ? <span className="text-danger">نقص {qty(l.shortage)}</span> : <span className="text-warning">زيادة {qty(l.overage)}</span>}</td>
                    <td className="px-2 py-2">{reasonLabels[l.reason ?? ""] ?? "—"}</td>
                    <td className="px-2 py-2">{placeLabels[l.place]} · {conditionLabels[l.condition]}{l.unknownSource && " · مجهولة المصدر"}</td>
                    <td className="px-2 py-2">{claimedLabels[l.claimedAgainst]}</td>
                    <td className="px-2 py-2">{attributionLabels[l.attribution]}</td>
                    {seeCost && <td className="px-2 py-2 tabular-nums">{l.value !== undefined && money(l.value)}</td>}
                  </tr>
                ))}
              </tbody>
            </table>
          </div>

          {evaluation && (
            <div className="space-y-2 rounded-xl bg-surface-alt p-3">
              <p className="font-semibold">تقييم التسامح {evaluation.eligible ? "· مؤهل، سُوّي آلياً باسم النظام" : "· غير مؤهل للتسوية الآلية"}</p>
              {evaluation.blockers.length > 0 && (
                <ul className="list-inside list-disc text-xs text-muted">{evaluation.blockers.map((b) => <li key={b}>{blockerLabels[b] ?? b}</li>)}</ul>
              )}
              <ul className="text-xs text-muted">
                {evaluation.lines.map((l) => (
                  <li key={l.productName}>{l.productName}: {qty(l.percent)}% {l.withinPercent ? "ضمن النسبة" : "فوق النسبة"} · {l.withinValue ? "ضمن القيمة" : "فوق القيمة"}{l.value !== undefined && ` (${money(l.value)})`}</li>
                ))}
              </ul>
            </div>
          )}

          {d.movements.length > 0 && (
            <div className="space-y-1">
              <p className="font-semibold">حركات التسوية</p>
              <ul className="text-xs text-muted">
                {d.movements.map((m, i) => <li key={i}>{m.productName}: {qty(m.quantity)}{m.unitCost !== undefined && ` بتكلفة ${money(m.unitCost)}`} · {m.byName} · {formatDateTime(m.occurredAtUtc)}</li>)}
              </ul>
            </div>
          )}
        </div>
      )}
    </Drawer>
  );
}
