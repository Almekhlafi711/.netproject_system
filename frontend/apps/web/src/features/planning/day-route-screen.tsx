import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { CalendarSearch, ChevronLeft, ChevronRight, Clock, Compass, Navigation, Route } from "lucide-react";
import { useAuth } from "../../lib/auth";
import { Button } from "../../components/ui/button";
import { Card, EmptyState } from "../../components/ui/card";
import { Badge, SelectInput } from "../../components/ui/fields";
import { PageHeader } from "../../components/ui/page-header";
import { Skeleton, stagger } from "../../components/ui/motion";
import { LazyMap } from "../../components/map/lazy-map";
import { customersApi } from "../customers/customers-api";
import { addDays, dayName, isoDate, planningApi, purposeOf, shortDate } from "./planning-api";

/**
 * مسار اليوم: ما يراه المندوب صباحاً — زياراته المعتمدة بترتيبها على الخريطة مع رابط الملاحة لكل محل.
 * المشرف ومدير المبيعات يختاران المندوب ليريا يومه. تنفيذ الزيارة نفسها يأتي مع التتبع الميداني (S3).
 */
export function DayRouteScreen() {
  const { user } = useAuth();
  const isRep = user?.scopeLevel === "Own";
  const [date, setDate] = useState(isoDate(new Date()));
  const [repId, setRepId] = useState("");
  const [selected, setSelected] = useState<string | null>(null);

  const reps = useQuery({ queryKey: ["crm", "reps"], queryFn: customersApi.reps, enabled: !isRep });
  const effectiveRep = isRep ? undefined : repId || reps.data?.[0]?.repId;
  const route = useQuery({ queryKey: ["planning", "day", date, effectiveRep], queryFn: () => planningApi.day(date, effectiveRep), enabled: isRep || !!effectiveRep });
  const stops = route.data?.stops ?? [];

  // يوم بلا زيارات: نعرض زر الانتقال لأقرب خطة منشورة بدل طريق مسدود
  const latest = useQuery({
    queryKey: ["planning", "latest-published", effectiveRep ?? "me"],
    queryFn: () => planningApi.plans({ page: 1, status: "Published", repId: effectiveRep }),
    enabled: route.isSuccess && stops.length === 0,
  });
  const nearest = latest.data?.items[0];

  const points = stops.filter((s) => s.latitude != null && s.longitude != null)
    .map((s) => ({ id: s.id, lat: s.latitude!, lng: s.longitude!, color: purposeOf(s.purpose).color, title: `${s.sequence}. ${s.customerName}`, subtitle: purposeOf(s.purpose).label, label: String(s.sequence) }));

  return (
    <section className="space-y-5">
      <PageHeader title={isRep ? "خطتي اليوم" : "مسار اليوم"} breadcrumb={["التخطيط", "مسار اليوم"]} icon={<Route className="size-5" />}
        subtitle={route.data?.planTitle ?? "من خطة السير المنشورة"} />

      <div className="flex flex-wrap items-center gap-3">
        <div className="flex items-center gap-1 rounded-xl bg-surface p-1 shadow-card ring-1 ring-line">
          <button onClick={() => setDate(addDays(date, -1))} className="rounded-lg p-2 hover:bg-surface-alt" aria-label="اليوم السابق"><ChevronRight className="size-4" /></button>
          <div className="min-w-36 text-center">
            <p className="text-sm font-bold">{dayName(date)}</p>
            <p className="text-xs text-muted">{shortDate(date)}</p>
          </div>
          <button onClick={() => setDate(addDays(date, 1))} className="rounded-lg p-2 hover:bg-surface-alt" aria-label="اليوم التالي"><ChevronLeft className="size-4" /></button>
        </div>
        {date !== isoDate(new Date()) && <button onClick={() => setDate(isoDate(new Date()))} className="text-sm font-semibold text-primary hover:underline">العودة لليوم</button>}
        {!isRep && (
          <div className="w-64">
            <SelectInput value={effectiveRep ?? ""} onChange={(e) => setRepId(e.target.value)} options={(reps.data ?? []).map((r) => ({ value: r.repId, label: r.name }))} aria-label="المندوب" />
          </div>
        )}
      </div>

      {route.isPending ? <Skeleton className="h-96 !rounded-xl" /> : stops.length === 0 ? (
        <Card>
          <EmptyState icon={<Compass className="size-6" />} title="لا زيارات مخططة لهذا اليوم" description="إما لا توجد خطة منشورة تغطي اليوم، أو أنه يوم عطلة."
            action={nearest && <Button variant="primary" icon={<CalendarSearch className="size-4" />} onClick={() => setDate(nearest.startDate)}>عرض «{nearest.title}»</Button>} />
        </Card>
      ) : (
        <div className="grid grid-cols-1 gap-4 xl:grid-cols-[minmax(0,420px)_1fr]">
          <ol className="space-y-2">
            {stops.map((s, i) => {
              const purpose = purposeOf(s.purpose);
              return (
                <li key={s.id} style={stagger(i)} onMouseEnter={() => setSelected(s.id)} onMouseLeave={() => setSelected(null)}
                  className={`stagger relative flex gap-3 rounded-xl bg-surface p-3 shadow-card ring-1 transition ${selected === s.id ? "ring-2 ring-primary" : "ring-line"}`}>
                  {i < stops.length - 1 && <span className="absolute start-[26px] top-12 h-[calc(100%-1.5rem)] w-0.5 bg-line" aria-hidden />}
                  <span className="z-[1] grid size-8 shrink-0 place-items-center rounded-full text-sm font-bold text-white ring-4 ring-surface" style={{ background: purpose.color }}>{s.sequence}</span>
                  <div className="min-w-0 flex-1">
                    <p className="font-bold">{s.customerName}</p>
                    <p className="mt-0.5 flex flex-wrap items-center gap-2 text-xs text-muted">
                      <Badge tone="slate">{purpose.label}</Badge>
                      {s.plannedTime && <span className="flex items-center gap-1" dir="ltr"><Clock className="size-3" />{s.plannedTime.slice(0, 5)}</span>}
                      <span dir="ltr" className="whitespace-nowrap font-mono text-faint">{s.customerCode}</span>
                    </p>
                  </div>
                  {s.latitude != null && (
                    <a target="_blank" rel="noreferrer" title="الملاحة إلى العميل"
                      href={`https://www.openstreetmap.org/directions?to=${s.latitude},${s.longitude}`}
                      className="grid size-9 shrink-0 place-items-center self-center rounded-full bg-primary-soft text-primary transition hover:bg-primary hover:text-primary-fg">
                      <Navigation className="size-4" />
                    </a>
                  )}
                </li>
              );
            })}
          </ol>
          <LazyMap height={560} points={points} route selectedId={selected} />
        </div>
      )}
    </section>
  );
}
