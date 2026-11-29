import { useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { CalendarX2, CheckCircle2, CloudUpload, PlugZap, RefreshCw, Send, Unplug, XCircle } from "lucide-react";
import { errorMessage } from "@smartrep/shared";
import { api } from "../../lib/api";
import { fmtDate, fmtDateTime, fmtNumber } from "../../lib/format";
import { Button } from "../../components/ui/button";
import { Card, EmptyState, StatCard } from "../../components/ui/card";
import { DataTable, type Column } from "../../components/ui/data-table";
import { DateInput } from "../../components/ui/date-picker";
import { StatusBadge } from "../../components/ui/fields";
import { PageHeader } from "../../components/ui/page-header";
import { Skeleton, stagger } from "../../components/ui/motion";
import { toast } from "../../components/ui/toast";

// ============================================================================
// التكامل مع ERP (FR-42، BR-21): حالة الاتصال، والأيام المنقضية التي لم تُرحَّل بعد، وتصدير يوم يدوياً، وسجل الدفعات
// مع إعادة إرسال المتعثر. الدفعة تُبنى مرة لكل فرع ويوم وتُرسل بمعرّفها نفسه عند الإعادة، فلا يتكرر القيد في ERP.
// ============================================================================

type BatchStatus = "Pending" | "Posted" | "Rejected";

interface BatchView {
  id: string; businessDate: string; branchCode: string; status: BatchStatus; lines: number; invoices: number; receipts: number; returns: number;
  invoicesTotal: number; receiptsTotal: number; returnsTotal: number; erpReference: string | null; error: string | null; attempts: number;
  createdAtUtc: string; lastAttemptAtUtc: string | null; postedAtUtc: string | null; requestedByName: string;
  /** عميل الـ API الذي أكد ترحيلها بالسحب (فارغ إن رُحّلت بالدفع الليلي أو اليدوي). */
  acknowledgedBy: string | null;
}

interface ErpBoard { reachable: boolean; reachError: string | null; lastClosedDay: string; missingDays: string[]; batches: BatchView[] }

interface ExportResult {
  batchId: string; date: string; branchCode: string; status: BatchStatus | "Empty"; lines: number; erpReference: string | null; error: string | null; alreadyPosted: boolean;
}

const erpApi = {
  board: () => api.get<ErpBoard>("/api/v1/erp/board"),
  exportDay: (date: string) => api.post<ExportResult[]>("/api/v1/erp/export", { date }),
  resend: (id: string) => api.post<ExportResult>(`/api/v1/erp/batches/${id}/resend`),
};

const statusInfo: Record<BatchStatus, { label: string; tone: "green" | "amber" | "red" }> = {
  Posted: { label: "مرحّلة", tone: "green" },
  Pending: { label: "معلّقة", tone: "amber" },
  Rejected: { label: "مرفوضة", tone: "red" },
};

/** ملخص نتيجة تصدير يوم في سطر واحد للتنبيه. */
function summarize(results: ExportResult[]): { text: string; ok: boolean } {
  const posted = results.filter((r) => r.status === "Posted").length;
  const failed = results.filter((r) => r.status === "Pending" || r.status === "Rejected").length;
  const empty = results.filter((r) => r.status === "Empty").length;
  const parts = [posted && `${posted} فرع مرحّل`, failed && `${failed} متعثر`, empty && `${empty} بلا مستندات`].filter(Boolean);
  return { text: parts.join(" · ") || "لا فروع", ok: failed === 0 };
}

export function ErpScreen() {
  const qc = useQueryClient();
  const board = useQuery({ queryKey: ["erp", "board"], queryFn: erpApi.board, refetchInterval: 60_000 });
  const [date, setDate] = useState("");
  const [last, setLast] = useState<ExportResult[] | null>(null);

  const exportDay = useMutation({
    mutationFn: erpApi.exportDay,
    onSuccess: (results) => {
      setLast(results);
      const s = summarize(results);
      (s.ok ? toast.success : toast.error)(`تصدير ${fmtDate(results[0]?.date ?? date)}: ${s.text}`);
      void qc.invalidateQueries({ queryKey: ["erp"] });
    },
    onError: (e) => toast.error(errorMessage(e)),
  });

  const resend = useMutation({
    mutationFn: erpApi.resend,
    onSuccess: (r) => {
      (r.status === "Posted" ? toast.success : toast.error)(r.status === "Posted" ? `رُحّلت الدفعة: ${r.erpReference}` : `لم تُرحَّل: ${r.error ?? "—"}`);
      void qc.invalidateQueries({ queryKey: ["erp"] });
    },
    onError: (e) => toast.error(errorMessage(e)),
  });

  const b = board.data;
  const batches = b?.batches ?? [];
  const posted = batches.filter((x) => x.status === "Posted");
  const stuck = batches.filter((x) => x.status !== "Posted");
  const postedSales = posted.reduce((s, x) => s + x.invoicesTotal, 0);
  const postedCollected = posted.reduce((s, x) => s + x.receiptsTotal, 0);

  const columns: Column<BatchView>[] = [
    { key: "date", header: "يوم العمل", value: (x) => x.businessDate, render: (x) => <span className="font-semibold tabular-nums">{fmtDate(x.businessDate)}</span> },
    { key: "branch", header: "الفرع", value: (x) => x.branchCode, render: (x) => <span className="whitespace-nowrap font-mono text-xs" dir="ltr">{x.branchCode}</span> },
    { key: "status", header: "الحالة", value: (x) => statusInfo[x.status].label, render: (x) => <StatusBadge map={statusInfo} value={x.status} /> },
    {
      key: "docs", header: "المستندات", value: (x) => x.lines,
      render: (x) => <span className="text-xs text-muted tabular-nums">{x.invoices} فاتورة · {x.receipts} سند · {x.returns} مرتجع</span>,
    },
    { key: "invoices", header: "المبيعات", value: (x) => x.invoicesTotal, render: (x) => <span className="tabular-nums">{fmtNumber(x.invoicesTotal)}</span> },
    { key: "receipts", header: "التحصيل", value: (x) => x.receiptsTotal, hidden: true, render: (x) => <span className="tabular-nums">{fmtNumber(x.receiptsTotal)}</span> },
    { key: "returns", header: "المرتجعات", value: (x) => x.returnsTotal, hidden: true, render: (x) => <span className="tabular-nums">{fmtNumber(x.returnsTotal)}</span> },
    {
      key: "ref", header: "مرجع ERP / السبب", value: (x) => x.erpReference ?? x.error,
      render: (x) => x.erpReference
        ? <span><span className="whitespace-nowrap font-mono text-xs" dir="ltr">{x.erpReference}</span>{x.acknowledgedBy && <span className="block text-[11px] text-faint">بالسحب: {x.acknowledgedBy}</span>}</span>
        : <span className="block max-w-xs">
            <span className="line-clamp-2 text-xs text-danger" title={x.error ?? ""}>{x.error ?? "—"}</span>
            {x.attempts > 0 && <span className="text-[10px] text-faint">{x.attempts} محاولة · آخرها {fmtDateTime(x.lastAttemptAtUtc ?? x.createdAtUtc)}</span>}
          </span>,
    },
    { key: "attempts", header: "المحاولات", value: (x) => x.attempts, hidden: true, render: (x) => <span className="tabular-nums">{x.attempts}</span> },
    {
      key: "at", header: "آخر محاولة", value: (x) => x.lastAttemptAtUtc ?? x.createdAtUtc, hidden: true,
      render: (x) => <span className="text-xs text-muted">{fmtDateTime(x.postedAtUtc ?? x.lastAttemptAtUtc ?? x.createdAtUtc)}</span>,
    },
    { key: "by", header: "بطلب من", value: (x) => x.requestedByName, hidden: true, render: (x) => x.requestedByName },
    {
      key: "actions", header: "", isAction: true,
      render: (x) => x.status !== "Posted" && (
        <Button size="sm" variant="secondary" icon={<RefreshCw className="size-3.5" />} disabled={resend.isPending}
          onClick={() => resend.mutate(x.id)}>إعادة إرسال</Button>
      ),
    },
  ];

  return (
    <section className="space-y-5">
      <PageHeader
        title="التكامل مع ERP"
        icon={<CloudUpload className="size-6" />}
        breadcrumb={["إدارة النظام", "التكامل مع ERP"]}
        subtitle="تصدير مستندات كل يوم عمل منقضٍ (فواتير، تحصيلات، مرتجعات) بدفعة واحدة لكل فرع، تلقائياً كل ليلة الساعة 22:45 (توقيت الخادم)."
        actions={<Button variant="secondary" icon={<RefreshCw className="size-4" />} onClick={() => void board.refetch()} disabled={board.isFetching}>تحديث</Button>}
      />

      {board.isPending ? (
        <div className="grid grid-cols-2 gap-3 lg:grid-cols-4">{[0, 1, 2, 3].map((i) => <Skeleton key={i} className="h-24" />)}</div>
      ) : board.error ? (
        <Card><EmptyState icon={<Unplug className="size-6" />} title="تعذر تحميل حالة التكامل" description={errorMessage(board.error)} /></Card>
      ) : b && (
        <>
          <div className="grid grid-cols-2 gap-3 lg:grid-cols-4">
            <StatCard style={stagger(0)} className="stagger" label="الاتصال بـ ERP" tone={b.reachable ? "success" : "danger"}
              icon={b.reachable ? <PlugZap className="size-5" /> : <Unplug className="size-5" />}
              value={b.reachable ? "متصل" : "غير متصل"} hint={b.reachable ? "يستجيب للطلبات الآن" : (b.reachError ?? "لا استجابة")} />
            <StatCard style={stagger(1)} className="stagger" label="دفعات مرحّلة" tone="primary" icon={<CheckCircle2 className="size-5" />}
              value={posted.length} hint={`مبيعات ${fmtNumber(postedSales, 0)} · تحصيل ${fmtNumber(postedCollected, 0)}`} />
            <StatCard style={stagger(2)} className="stagger" label="دفعات متعثرة" tone={stuck.length ? "warning" : "success"} icon={<XCircle className="size-5" />}
              value={stuck.length} hint={stuck.length ? "تُعاد آلياً ليلاً، أو أعد إرسالها الآن" : "لا شيء عالق"} />
            <StatCard style={stagger(3)} className="stagger" label="أيام لم تُصدَّر (آخر أسبوعين)" tone={b.missingDays.length ? "warning" : "success"}
              icon={<CalendarX2 className="size-5" />} value={b.missingDays.length} hint={`آخر يوم مغلق: ${fmtDate(b.lastClosedDay)}`} />
          </div>

          <div className="grid grid-cols-1 gap-4 lg:grid-cols-3">
            <Card className="lg:col-span-2">
              <h2 className="font-bold text-fg">أيام لم تُرحَّل بعد</h2>
              <p className="mt-0.5 text-xs text-muted">أيام فيها مستندات مرحّلة لم تصل ERP بعد (أيام العطل لا تظهر). التصدير آمن للتكرار: اليوم المرحّل لا يُرسل مرتين.</p>
              {b.missingDays.length === 0 ? (
                <p className="mt-4 flex items-center gap-2 text-sm text-success"><CheckCircle2 className="size-4" /> كل الأيام المنقضية مرحّلة.</p>
              ) : (
                <div className="mt-3 flex flex-wrap gap-2">
                  {b.missingDays.map((d) => (
                    <button key={d} disabled={exportDay.isPending} onClick={() => exportDay.mutate(d)}
                      className="lift inline-flex items-center gap-1.5 rounded-lg bg-warning-soft px-3 py-1.5 text-sm font-semibold text-warning disabled:opacity-50">
                      <Send className="size-3.5" /> {fmtDate(d, { day: "numeric", month: "short" })}
                    </button>
                  ))}
                </div>
              )}
            </Card>
            <Card>
              <h2 className="font-bold text-fg">تصدير يوم محدد</h2>
              <p className="mt-0.5 text-xs text-muted">لأي يوم منقضٍ؛ اليوم الجاري يُصدَّر بعد انتهائه.</p>
              <div className="mt-3 flex gap-2">
                <DateInput value={date} max={b.lastClosedDay} onChange={(e) => setDate(e.target.value)} className="flex-1" aria-label="يوم العمل" />
                <Button variant="primary" icon={<CloudUpload className="size-4" />} disabled={!date || exportDay.isPending} onClick={() => exportDay.mutate(date)}>
                  {exportDay.isPending ? "جارٍ…" : "تصدير"}
                </Button>
              </div>
              {last && (
                <ul className="mt-3 space-y-1.5 border-t border-line pt-3 text-xs">
                  {last.map((r) => (
                    <li key={`${r.branchCode}-${r.batchId}`} className="flex items-center justify-between gap-2">
                      <span className="whitespace-nowrap font-mono" dir="ltr">{r.branchCode}</span>
                      <span className={r.status === "Posted" ? "text-success" : r.status === "Empty" ? "text-muted" : "text-danger"}>
                        {r.status === "Empty" ? "بلا مستندات" : r.alreadyPosted ? `مرحّلة سابقاً (${r.erpReference})` : r.status === "Posted" ? `${r.lines} مستند → ${r.erpReference}` : (r.error ?? "متعثرة")}
                      </span>
                    </li>
                  ))}
                </ul>
              )}
            </Card>
          </div>

          <div>
            <h2 className="mb-2 font-bold text-fg">سجل الدفعات</h2>
            <DataTable columns={columns} rows={batches} rowKey={(x) => x.id} total={batches.length} page={1} pageSize={Math.max(batches.length, 1)}
              onPageChange={() => {}} exportName="erp-batches" emptyText="لم تُصدَّر أي دفعة بعد." />
          </div>
        </>
      )}
    </section>
  );
}
