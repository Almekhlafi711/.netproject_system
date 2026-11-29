import { useId, useMemo, useState } from "react";

/**
 * رسوم بيانية خفيفة مرسومة بـ SVG مباشرة (بلا مكتبة خارجية):
 * تتبع ألوان الهوية والوضع الداكن، وتُرسم بحركة عند الظهور، وتعرض القيمة عند المرور بالمؤشر.
 * محور الزمن من اليمين لليسار مثل اتجاه القراءة في الواجهة العربية: الأقدم يميناً والأحدث يساراً.
 */

export interface Point { label: string; value: number }

/** منحنى صغير داخل بطاقات المؤشرات. */
export function Sparkline({ data, color = "var(--sr-primary)", height = 36 }: { data: number[]; color?: string; height?: number }) {
  const id = useId();
  const width = 120;
  if (data.length < 2) return null;
  // القيم قد تكون سالبة (صافي ربح أسبوع خاسر): المقياس من أصغر قيمة إلى أكبرها مع الصفر دائماً، والمساحة تُغلق على خط الصفر
  const min = Math.min(...data, 0);
  const max = Math.max(...data, 0);
  const range = max - min || 1;
  const y = (v: number) => 3 + ((max - v) / range) * (height - 6);
  const step = width / (data.length - 1);
  const pts = data.map((v, i) => [width - i * step, y(v)] as const);
  const line = pts.map(([x, py], i) => `${i ? "L" : "M"}${x},${py}`).join(" ");
  const zero = y(0);
  return (
    <svg viewBox={`0 0 ${width} ${height}`} className="h-9 w-full" preserveAspectRatio="none" aria-hidden>
      <defs>
        <linearGradient id={id} x1="0" y1="0" x2="0" y2="1">
          <stop offset="0%" stopColor={color} stopOpacity="0.28" />
          <stop offset="100%" stopColor={color} stopOpacity="0" />
        </linearGradient>
      </defs>
      <path d={`${line} L${pts.at(-1)![0]},${zero} L${pts[0]![0]},${zero} Z`} fill={`url(#${id})`} />
      {min < 0 && <line x1="0" x2={width} y1={zero} y2={zero} stroke="currentColor" strokeOpacity="0.2" strokeDasharray="3 3" />}
      <path d={line} fill="none" stroke={color} strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" className="animate-draw" style={{ ["--len" as string]: 400 }} />
    </svg>
  );
}

/** سلسلة مقارنة تُرسم خطاً متقطعاً فوق المساحة (مثل: التحصيل مقابل المبيعات). */
export interface CompareSeries { values: number[]; color: string; label: string }

const AREA_WIDTH = 640;
const AREA_PAD = { top: 16, right: 12, bottom: 28, left: 12 } as const;

/** رسم مساحي للنشاط اليومي مع محاور خفيفة وتلميح عند المرور، وسلسلة مقارنة اختيارية. */
export function AreaChart({
  data, color = "var(--sr-primary)", height = 220, format = (v) => String(v), label, compare,
}: { data: Point[]; color?: string; height?: number; format?: (v: number) => string; label?: string; compare?: CompareSeries }) {
  const id = useId();
  const [hover, setHover] = useState<number | null>(null);
  const width = AREA_WIDTH;
  const pad = AREA_PAD;

  const { pts, line, area, max, cmp } = useMemo(() => {
    const maxValue = Math.max(...data.map((d) => d.value), ...(compare?.values ?? []), 1);
    const w = AREA_WIDTH - AREA_PAD.left - AREA_PAD.right;
    const h = height - AREA_PAD.top - AREA_PAD.bottom;
    const step = data.length > 1 ? w / (data.length - 1) : w;
    const points = data.map((d, i) => [AREA_WIDTH - AREA_PAD.right - i * step, AREA_PAD.top + h - (d.value / maxValue) * h] as const);
    // منحنى ناعم (Catmull-Rom مبسّط) بدل الخطوط المكسورة
    const path = points.reduce((acc, [x, y], i, arr) => {
      if (i === 0) return `M${x},${y}`;
      const [px, py] = arr[i - 1]!;
      const cx = (px + x) / 2;
      return `${acc} C${cx},${py} ${cx},${y} ${x},${y}`;
    }, "");
    const base = AREA_PAD.top + h;
    const cmpPoints = (compare?.values ?? []).map((v, i) => [AREA_WIDTH - AREA_PAD.right - i * step, AREA_PAD.top + h - (v / maxValue) * h] as const);
    const cmpPath = cmpPoints.reduce((acc, [x, y], i, arr) => {
      if (i === 0) return `M${x},${y}`;
      const [px, py] = arr[i - 1]!;
      const cx = (px + x) / 2;
      return `${acc} C${cx},${py} ${cx},${y} ${x},${y}`;
    }, "");
    return { pts: points, line: path, area: `${path} L${points.at(-1)![0]},${base} L${points[0]![0]},${base} Z`, max: maxValue, cmp: cmpPath };
  }, [data, height, compare]);

  if (data.length === 0) return null;

  return (
    <div className="relative">
      <svg viewBox={`0 0 ${width} ${height}`} className="w-full" style={{ height }} role="img" aria-label="رسم بياني للنشاط اليومي"
        onMouseLeave={() => setHover(null)}>
        <defs>
          <linearGradient id={id} x1="0" y1="0" x2="0" y2="1">
            <stop offset="0%" stopColor={color} stopOpacity="0.25" />
            <stop offset="100%" stopColor={color} stopOpacity="0" />
          </linearGradient>
        </defs>
        {[0.25, 0.5, 0.75, 1].map((f) => (
          <line key={f} x1={pad.left} x2={width - pad.right} y1={pad.top + (height - pad.top - pad.bottom) * (1 - f)} y2={pad.top + (height - pad.top - pad.bottom) * (1 - f)}
            stroke="var(--sr-line)" strokeDasharray="4 6" />
        ))}
        <path d={area} fill={`url(#${id})`} className="animate-in" />
        <path d={line} fill="none" stroke={color} strokeWidth="2.5" strokeLinecap="round" className="animate-draw" style={{ ["--len" as string]: 1600 }} />
        {compare && cmp && <path d={cmp} fill="none" stroke={compare.color} strokeWidth="2" strokeDasharray="6 5" strokeLinecap="round" className="animate-in" />}
        {pts.map(([x, y], i) => (
          <g key={i}>
            {/* منطقة تفاعل عريضة لكل نقطة */}
            <rect x={x - (width / data.length) / 2} y={0} width={width / data.length} height={height} fill="transparent" onMouseEnter={() => setHover(i)} />
            {(hover === i || data[i]!.value > 0) && <circle cx={x} cy={y} r={hover === i ? 5 : 3} fill="var(--sr-surface)" stroke={color} strokeWidth="2" />}
            {i % Math.ceil(data.length / 7) === 0 && (
              <text x={x} y={height - 8} textAnchor="middle" fontSize="11" fill="var(--sr-faint)">{data[i]!.label}</text>
            )}
          </g>
        ))}
        {hover !== null && <line x1={pts[hover]![0]} x2={pts[hover]![0]} y1={pad.top} y2={height - pad.bottom} stroke={color} strokeOpacity="0.3" />}
      </svg>
      {hover !== null && (
        <div className="animate-scale-in pointer-events-none absolute -translate-x-1/2 rounded-lg bg-header px-2.5 py-1.5 text-xs text-white shadow-pop"
          style={{ left: `${(pts[hover]![0] / width) * 100}%`, top: Math.max(0, (pts[hover]![1] / height) * 100 - 6) + "%" }}>
          <p className="opacity-70">{data[hover]!.label}</p>
          <p><i className="me-1.5 inline-block size-2 rounded-full" style={{ background: color }} />{label && `${label}: `}<b className="tabular-nums">{format(data[hover]!.value)}</b></p>
          {compare && <p><i className="me-1.5 inline-block size-2 rounded-full" style={{ background: compare.color }} />{compare.label}: <b className="tabular-nums">{format(compare.values[hover] ?? 0)}</b></p>}
        </div>
      )}
      <span className="sr-only">أعلى قيمة {format(max)}</span>
    </div>
  );
}

/** رسم حلقي للتوزيع مع مفتاح تفاعلي: المرور على شريحة يبرزها ويعرض نسبتها. */
export function DonutChart({
  data, colors, centerLabel, format = (v) => String(v),
}: { data: Point[]; colors: string[]; centerLabel: string; format?: (v: number) => string }) {
  const [active, setActive] = useState<number | null>(null);
  const total = data.reduce((s, d) => s + d.value, 0);
  const radius = 62;
  const circumference = 2 * Math.PI * radius;

  let offset = 0;
  const segments = data.map((d, i) => {
    const length = total ? (d.value / total) * circumference : 0;
    const seg = { ...d, color: colors[i % colors.length]!, length, offset };
    offset += length;
    return seg;
  });

  const shown = active !== null ? segments[active] : null;

  return (
    <div className="flex flex-wrap items-center gap-6">
      <div className="relative size-44 shrink-0">
        <svg viewBox="0 0 160 160" className="size-full -rotate-90" role="img" aria-label="توزيع المستندات حسب النوع">
          <circle cx="80" cy="80" r={radius} fill="none" stroke="var(--sr-surface-alt)" strokeWidth="18" />
          {segments.map((s, i) => (
            <circle key={s.label} cx="80" cy="80" r={radius} fill="none" stroke={s.color}
              strokeWidth={active === i ? 22 : 18}
              strokeDasharray={`${Math.max(0, s.length - 2)} ${circumference}`}
              strokeDashoffset={-s.offset}
              className="cursor-pointer transition-[stroke-width] duration-200"
              style={{ opacity: active === null || active === i ? 1 : 0.35 }}
              onMouseEnter={() => setActive(i)} onMouseLeave={() => setActive(null)} />
          ))}
        </svg>
        <div className="absolute inset-0 grid place-items-center text-center">
          <div>
            <p className="text-xl font-bold tabular-nums">{format(shown ? shown.value : total)}</p>
            <p className="text-xs text-muted">{shown ? `${Math.round((shown.value / Math.max(total, 1)) * 100)}% · ${shown.label}` : centerLabel}</p>
          </div>
        </div>
      </div>
      <ul className="min-w-40 flex-1 space-y-1.5">
        {segments.map((s, i) => (
          <li key={s.label}>
            <button onMouseEnter={() => setActive(i)} onMouseLeave={() => setActive(null)} onFocus={() => setActive(i)} onBlur={() => setActive(null)}
              className={`flex w-full items-center gap-2 rounded-lg px-2 py-1 text-sm transition ${active === i ? "bg-surface-alt" : ""}`}>
              <span className="size-2.5 rounded-full" style={{ background: s.color }} />
              <span className="flex-1 text-start text-muted">{s.label}</span>
              <b className="tabular-nums">{format(s.value)}</b>
            </button>
          </li>
        ))}
      </ul>
    </div>
  );
}

/** خطوة في مخطط الشلال: مجموع مرحلي (يُرسم من الصفر) أو تغيير (يُرسم من الرصيد الجاري). */
export interface WaterfallStep { label: string; value: number; total?: boolean; hint?: string }

/**
 * مخطط الشلال لسلسلة صافي الربح (القسم 3.3.5): من إجمالي المبيعات، تنزل الخصومات والمرتجعات وتكلفة البضاعة والتكاليف
 * خطوة خطوة حتى صافي الربح. المجاميع المرحلية أعمدة كاملة، والتغييرات أعمدة معلّقة (الزيادة خضراء والنقص أحمر).
 * يبدأ من اليمين مع اتجاه القراءة العربية.
 */
export function WaterfallChart({
  steps, height = 300, format = (v) => String(v), totalColor = "var(--sr-primary)", base,
}: { steps: WaterfallStep[]; height?: number; format?: (v: number) => string; totalColor?: string; base?: number }) {
  const [hover, setHover] = useState<number | null>(null);
  const width = 760;
  const pad = { top: 26, right: 8, bottom: 46, left: 8 };

  const bars = useMemo(() => {
    let running = 0;
    return steps.map((s) => {
      const from = s.total ? 0 : running;
      const to = s.total ? s.value : running + s.value;
      running = to;
      return { ...s, from, to };
    });
  }, [steps]);

  if (bars.length === 0) return null;
  const max = Math.max(...bars.map((b) => Math.max(b.from, b.to)), 1);
  const min = Math.min(0, ...bars.map((b) => Math.min(b.from, b.to)));
  const h = height - pad.top - pad.bottom;
  const y = (v: number) => pad.top + ((max - v) / (max - min)) * h;
  const slot = (width - pad.left - pad.right) / bars.length;
  const barWidth = Math.min(46, slot * 0.62);
  const x = (i: number) => width - pad.right - slot * (i + 0.5);

  return (
    <div className="relative">
      <svg viewBox={`0 0 ${width} ${height}`} className="w-full" style={{ height }} role="img" aria-label="مخطط سلسلة صافي الربح" onMouseLeave={() => setHover(null)}>
        <line x1={pad.left} x2={width - pad.right} y1={y(0)} y2={y(0)} stroke="var(--sr-line)" />
        {bars.map((b, i) => {
          const top = y(Math.max(b.from, b.to));
          const barHeight = Math.max(2, Math.abs(y(b.from) - y(b.to)));
          const fill = b.total ? (b.value < 0 ? "var(--sr-danger)" : totalColor) : b.value >= 0 ? "var(--sr-success)" : "var(--sr-danger)";
          const words = b.label.split(" ");
          const lines = words.length > 2 ? [words.slice(0, Math.ceil(words.length / 2)).join(" "), words.slice(Math.ceil(words.length / 2)).join(" ")] : words.length === 2 && b.label.length > 12 ? words : [b.label];
          return (
            <g key={b.label} onMouseEnter={() => setHover(i)} className="cursor-default">
              <rect x={x(i) - slot / 2} y={0} width={slot} height={height} fill={hover === i ? "var(--sr-surface-alt)" : "transparent"} opacity={0.6} />
              {i < bars.length - 1 && (
                <line x1={x(i) - barWidth / 2} x2={x(i + 1) + barWidth / 2} y1={y(b.to)} y2={y(b.to)} stroke="var(--sr-faint)" strokeDasharray="3 3" strokeOpacity={0.6} />
              )}
              <rect x={x(i) - barWidth / 2} y={top} width={barWidth} height={barHeight} rx={4} fill={fill} opacity={b.total ? 1 : 0.85}
                className="origin-bottom animate-in" style={{ animationDelay: `${i * 40}ms` }} />
              <text x={x(i)} y={top - 6} textAnchor="middle" fontSize="11" fontWeight={b.total ? 700 : 500} fill={b.total ? "var(--sr-fg)" : "var(--sr-muted)"}>
                {b.total ? format(b.value) : `\u200E${b.value >= 0 ? "+" : "−"}${format(Math.abs(b.value))}`}
              </text>
              {lines.map((line, li) => (
                <text key={li} x={x(i)} y={height - pad.bottom + 16 + li * 13} textAnchor="middle" fontSize="10.5" fontWeight={b.total ? 700 : 400}
                  fill={b.total ? "var(--sr-fg)" : "var(--sr-muted)"}>{line}</text>
              ))}
            </g>
          );
        })}
      </svg>
      {hover !== null && (
        <div className="animate-scale-in pointer-events-none absolute top-2 -translate-x-1/2 rounded-lg bg-header px-2.5 py-1.5 text-xs text-white shadow-pop"
          style={{ left: `${(x(hover) / width) * 100}%` }}>
          <p className="font-semibold">{bars[hover]!.label}</p>
          <p className="tabular-nums">{format(bars[hover]!.value)}{base ? ` · ${((bars[hover]!.value / base) * 100).toFixed(1)}% من صافي المبيعات` : ""}</p>
          {bars[hover]!.hint && <p className="opacity-70">{bars[hover]!.hint}</p>}
        </div>
      )}
    </div>
  );
}

/** نقطة بقيمة موقّعة وتلميح إضافي (مثل صافي الربح اليومي مع مبيعاته). */
export interface SignedPoint { label: string; value: number; detail?: string }

/** أعمدة موقّعة حول خط الصفر: الربح أخضر والخسارة حمراء (صافي الربح اليومي). الأقدم يميناً. */
export function SignedBarChart({ data, height = 220, format = (v) => String(v) }: { data: SignedPoint[]; height?: number; format?: (v: number) => string }) {
  const [hover, setHover] = useState<number | null>(null);
  const width = 640;
  const pad = { top: 14, right: 8, bottom: 26, left: 8 };
  if (data.length === 0) return null;
  const max = Math.max(...data.map((d) => d.value), 1);
  const min = Math.min(...data.map((d) => d.value), 0);
  const h = height - pad.top - pad.bottom;
  const y = (v: number) => pad.top + ((max - v) / (max - min || 1)) * h;
  const slot = (width - pad.left - pad.right) / data.length;
  const x = (i: number) => width - pad.right - slot * (i + 0.5);
  const barWidth = Math.max(2, Math.min(18, slot * 0.7));

  return (
    <div className="relative">
      <svg viewBox={`0 0 ${width} ${height}`} className="w-full" style={{ height }} role="img" aria-label="صافي الربح اليومي" onMouseLeave={() => setHover(null)}>
        {[0.5, 1].map((f) => (
          <line key={f} x1={pad.left} x2={width - pad.right} y1={y(max * f)} y2={y(max * f)} stroke="var(--sr-line)" strokeDasharray="4 6" />
        ))}
        <line x1={pad.left} x2={width - pad.right} y1={y(0)} y2={y(0)} stroke="var(--sr-faint)" strokeOpacity={0.5} />
        {data.map((d, i) => (
          <g key={i} onMouseEnter={() => setHover(i)}>
            <rect x={x(i) - slot / 2} y={0} width={slot} height={height} fill="transparent" />
            <rect x={x(i) - barWidth / 2} y={Math.min(y(0), y(d.value))} width={barWidth} height={Math.max(1, Math.abs(y(d.value) - y(0)))} rx={2}
              fill={d.value >= 0 ? "var(--sr-success)" : "var(--sr-danger)"} opacity={hover === null || hover === i ? 0.9 : 0.45} />
            {i % Math.ceil(data.length / 7) === 0 && <text x={x(i)} y={height - 8} textAnchor="middle" fontSize="11" fill="var(--sr-faint)">{d.label}</text>}
          </g>
        ))}
      </svg>
      {hover !== null && (
        <div className="animate-scale-in pointer-events-none absolute top-1 -translate-x-1/2 rounded-lg bg-header px-2.5 py-1.5 text-xs text-white shadow-pop"
          style={{ left: `${(x(hover) / width) * 100}%` }}>
          <p className="opacity-70">{data[hover]!.label}</p>
          <p>صافي الربح: <b className="tabular-nums">{format(data[hover]!.value)}</b></p>
          {data[hover]!.detail && <p className="opacity-80">{data[hover]!.detail}</p>}
        </div>
      )}
    </div>
  );
}
