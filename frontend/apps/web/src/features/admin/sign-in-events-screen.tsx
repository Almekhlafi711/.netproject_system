import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { Laptop, LogIn, Smartphone } from "lucide-react";
import { errorMessage } from "@smartrep/shared";
import { fmtDateTime, toIso } from "../../lib/format";
import { DataTable, type Column } from "../../components/ui/data-table";
import { DateInput } from "../../components/ui/date-picker";
import { Badge, SearchInput, SelectInput } from "../../components/ui/fields";
import { PageHeader } from "../../components/ui/page-header";
import { identityApi, signInOutcomeInfo, type SignInEventItem, type SignInOutcome } from "./identity-api";

const PAGE_SIZE = 50;

const outcomeOf = (e: SignInEventItem) => (e.outcome in signInOutcomeInfo ? (e.outcome as SignInOutcome) : null);

/** بداية اليوم المختار ونهايته بتوقيت المستخدم، بصيغة UTC التي يقبلها الخادم. */
const dayStartUtc = (day: string) => (day ? new Date(`${day}T00:00:00`).toISOString() : undefined);
const dayEndUtc = (day: string) => (day ? new Date(`${day}T23:59:59.999`).toISOString() : undefined);

/**
 * يفتح على آخر 30 يوماً (اليوم و29 قبله) بقرار بوابة سبرنت 1: البحث النصي في السنة كلها يمسح الجدول (نصف ثانية بمئة ألف
 * محاولة)، وفي الشهر الأخير أجزاء من الثانية. ومسح «من» يعيد السجل كله لمن أراده.
 */
function defaultFrom() {
  const day = new Date();
  day.setDate(day.getDate() - 29);
  return toIso(day);
}

/**
 * سجل الدخول (F1.5، UC-01): كل محاولة بنتيجتها، ناجحة أو مرفوضة، حتى باسم غير موجود. للقراءة فقط، والأحدث أولاً،
 * ويُحتفظ به بحسب السياسة (12 شهراً افتراضياً).
 */
export function SignInEventsScreen() {
  const [page, setPage] = useState(1);
  const [search, setSearch] = useState("");
  const [outcome, setOutcome] = useState<"" | SignInOutcome>("");
  const [from, setFrom] = useState(defaultFrom);
  const [to, setTo] = useState("");
  const events = useQuery({
    queryKey: ["identity", "sign-in-events", page, search, outcome, from, to],
    queryFn: () => identityApi.signInEvents({
      page, pageSize: PAGE_SIZE, search, outcome: outcome || undefined, fromUtc: dayStartUtc(from), toUtc: dayEndUtc(to),
    }),
    placeholderData: (p) => p,
  });
  const reset = (apply: () => void) => { apply(); setPage(1); };

  const columns: Column<SignInEventItem>[] = [
    { key: "at", header: "الوقت", value: (e) => e.atUtc, render: (e) => fmtDateTime(e.atUtc, { day: "numeric", month: "short", hour: "2-digit", minute: "2-digit", second: "2-digit" }) },
    {
      key: "user", header: "المستخدم", value: (e) => e.fullName ?? e.userName,
      render: (e) => (
        <span>
          <b className="block">{e.fullName ?? <span className="text-faint">لا حساب بهذا الاسم</span>}</b>
          <span className="font-mono text-xs text-faint" dir="ltr">{e.userName}</span>
        </span>
      ),
    },
    {
      key: "outcome", header: "النتيجة", value: (e) => outcomeOf(e) ? signInOutcomeInfo[outcomeOf(e)!].label : e.outcome,
      render: (e) => {
        const o = outcomeOf(e);
        return o ? <Badge tone={signInOutcomeInfo[o].tone} dot>{signInOutcomeInfo[o].label}</Badge> : <Badge>{e.outcome}</Badge>;
      },
    },
    {
      key: "device", header: "الجهاز", value: (e) => e.platform,
      render: (e) => (
        <span className="flex items-center gap-1.5 text-sm" title={e.deviceId}>
          {e.platform === "web" ? <Laptop className="size-4 text-muted" /> : <Smartphone className="size-4 text-muted" />}
          {e.platform === "web" ? "متصفح" : e.platform}
        </span>
      ),
    },
    { key: "ip", header: "العنوان", value: (e) => e.ipAddress, render: (e) => <span className="font-mono text-xs" dir="ltr">{e.ipAddress ?? "—"}</span> },
  ];

  return (
    <section className="space-y-5">
      <PageHeader title="سجل الدخول" breadcrumb={["إدارة النظام", "سجل الدخول"]} icon={<LogIn className="size-5" />}
        subtitle="كل محاولة دخول بنتيجتها، ناجحة أو مرفوضة، حتى باسم غير موجود. للقراءة فقط. يفتح على آخر 30 يوماً، وامسح «من» للسجل كله." />
      <DataTable columns={columns} rows={events.data?.items} rowKey={(e) => e.id} total={events.data?.totalCount} page={page} pageSize={PAGE_SIZE}
        onPageChange={setPage} isLoading={events.isPending} error={events.error ? errorMessage(events.error) : null} exportName="sign-in-events"
        emptyText="لا محاولات مطابقة." quickSearch={false}
        filters={<>
          <div className="min-w-48 flex-1 sm:max-w-xs"><SearchInput value={search} onChange={(v) => reset(() => setSearch(v))} placeholder="اسم الدخول أو الاسم…" /></div>
          <SelectInput aria-label="النتيجة" className="!w-48" value={outcome} onChange={(e) => reset(() => setOutcome(e.target.value as "" | SignInOutcome))}
            options={[{ value: "", label: "كل النتائج" }, ...(Object.keys(signInOutcomeInfo) as SignInOutcome[]).map((o) => ({ value: o, label: signInOutcomeInfo[o].label }))]} />
          <DateInput value={from} max={to || undefined} onChange={(e) => reset(() => setFrom(e.target.value))} aria-label="من يوم" placeholder="من" className="!w-36" />
          <DateInput value={to} min={from || undefined} onChange={(e) => reset(() => setTo(e.target.value))} aria-label="إلى يوم" placeholder="إلى" className="!w-36" />
        </>} />
    </section>
  );
}
