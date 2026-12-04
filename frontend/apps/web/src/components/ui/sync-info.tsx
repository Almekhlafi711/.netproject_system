import { fmtDateTime, fmtRelative } from "../../lib/format";
import { Badge } from "./fields";

/**
 * مصدر السجل وآخر مزامنة له (ADR-0007، ADR-0009): النظام المصدر في نظام الشركة ووقت آخر تغيير طُبِّق منه، أو «يدوي» لما لم
 * يأتِ منه (بيانات قديمة قبل ربطها، أو عميل محلي من مستهدف معتمد).
 */
export function SyncInfo({ source, syncedAtUtc }: { source: string | null | undefined; syncedAtUtc: string | null | undefined }) {
  if (!source) return <Badge tone="slate">يدوي</Badge>;
  return (
    <span className="inline-flex items-center gap-1.5 text-sm" title={syncedAtUtc ? fmtDateTime(syncedAtUtc) : undefined}>
      <Badge tone="blue">{source}</Badge>
      <span className="text-muted">{syncedAtUtc ? fmtRelative(syncedAtUtc) : "لم يُزامَن"}</span>
    </span>
  );
}
