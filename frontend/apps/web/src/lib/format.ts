/**
 * تنسيق موحد للأرقام والتواريخ في الواجهة كلها.
 * النص عربي، لكن الأرقام لاتينية (0-9) دائماً في كل المتصفحات: "ar" وحدها تعطي أرقاماً هندية (٠-٩)
 * في Firefox و Safari وبعض إصدارات Edge والهواتف. لذلك نثبّت نظام الترقيم بامتداد Unicode: nu-latn.
 */
export const LOCALE = "ar-u-nu-latn";

const indic = /[٠-٩۰-۹]/g;

/** يحوّل الأرقام الهندية والفارسية والفواصل العربية إلى لاتينية (لما يكتبه المستخدم بلوحة مفاتيح عربية). */
export function toLatinDigits(value: string): string {
  return value
    .replace(indic, (d) => String(d.charCodeAt(0) - (d.charCodeAt(0) >= 0x06f0 ? 0x06f0 : 0x0660)))
    .replace(/٫/g, ".")
    .replace(/٬/g, ",");
}

const numberFormats = new Map<number, Intl.NumberFormat>();

/**
 * رقم بفواصل الآلاف وأرقام لاتينية. العدد الصحيح بلا كسور، وما فيه كسر يُعرض بعدد ثابت من المنازل
 * (216,360.50 لا 216,360.5) فتصطف المبالغ في الجداول ولا تختلف صيغتها بين صف وآخر.
 */
export function fmtNumber(value: number | null | undefined, maxFraction = 2): string {
  if (value === null || value === undefined || Number.isNaN(value)) return "—";
  const factor = 10 ** maxFraction;
  const whole = Math.round(value * factor) % factor === 0;
  const digits = whole ? 0 : maxFraction;
  let f = numberFormats.get(digits);
  if (!f) numberFormats.set(digits, (f = new Intl.NumberFormat("en-US", { minimumFractionDigits: digits, maximumFractionDigits: digits })));
  const text = f.format(value);
  // علامة اتجاه (LRM) قبل الإشارة السالبة: في سطر عربي تقفز الإشارة لنهاية الرقم («70,427-») دونها
  return value < 0 ? LRM + text : text;
}

/** علامة الاتجاه من اليسار لليمين: تُسبق بها الإشارات (+ −) في النص العربي لتبقى قبل الرقم. */
export const LRM = "\u200E";

/** مبلغ بالريال (بلا كسور، كما في فواتير التوزيع). */
export const fmtMoney = (value: number | null | undefined) => fmtNumber(value, 0);

/** مبلغ مختصر للمحاور والبطاقات الضيقة: 1.25M، 350K؛ والإشارة السالبة تبقى قبل الرقم في السطر العربي. */
export function fmtCompact(value: number | null | undefined): string {
  if (value === null || value === undefined || Number.isNaN(value)) return "—";
  const a = Math.abs(value);
  const text = a >= 1e6 ? `${(a / 1e6).toFixed(2)}M` : a >= 1e3 ? `${Math.round(a / 1e3)}K` : String(Math.round(a));
  return value < 0 ? `${LRM}−${text}` : text;
}

/** نسبة مئوية بمنزلة عشرية واحدة. */
export const fmtPercent = (value: number | null | undefined) => (value == null ? "—" : `${fmtNumber(value, 1)}%`);

type DateInput = string | number | Date;
const asDate = (d: DateInput) => (d instanceof Date ? d : typeof d === "string" && /^\d{4}-\d{2}-\d{2}$/.test(d) ? fromIso(d) : new Date(d));

/** تاريخ بصيغة عربية بأرقام لاتينية، مثل: 11 أكتوبر 2026. */
export const fmtDate = (d: DateInput, options: Intl.DateTimeFormatOptions = { day: "numeric", month: "short", year: "numeric" }) =>
  asDate(d).toLocaleDateString(LOCALE, options);

/** تاريخ ووقت مختصر، مثل: 11 أكتوبر، 03:26 م. */
export const fmtDateTime = (d: DateInput, options: Intl.DateTimeFormatOptions = { day: "numeric", month: "short", hour: "2-digit", minute: "2-digit" }) =>
  asDate(d).toLocaleString(LOCALE, options);

/** الوقت فقط، مثل: 03:26 م. */
export const fmtTime = (d: DateInput) => asDate(d).toLocaleTimeString(LOCALE, { hour: "2-digit", minute: "2-digit" });

/** اسم اليوم، مثل: السبت. */
export const fmtWeekday = (d: DateInput, style: "long" | "short" = "long") => asDate(d).toLocaleDateString(LOCALE, { weekday: style });

/** الشهر والسنة، مثل: أكتوبر 2026. */
export const fmtMonth = (d: DateInput) => asDate(d).toLocaleDateString(LOCALE, { month: "long", year: "numeric" });

/** تاريخ محلي بصيغة yyyy-mm-dd (لا toISOString لأنها بتوقيت UTC فتُرجع يوم أمس بعد منتصف الليل). */
export function toIso(d: Date): string {
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-${String(d.getDate()).padStart(2, "0")}`;
}

/** يحلّل yyyy-mm-dd كتاريخ محلي. */
export function fromIso(iso: string): Date {
  const [y, m, d] = iso.split("-").map(Number);
  return new Date(y!, (m ?? 1) - 1, d ?? 1);
}

const relative = new Intl.RelativeTimeFormat(LOCALE, { numeric: "auto" });

/** زمن نسبي، مثل: قبل 5 دقائق، أمس. */
export function fmtRelative(d: DateInput): string {
  const seconds = (asDate(d).getTime() - Date.now()) / 1000;
  const abs = Math.abs(seconds);
  if (abs < 60) return "الآن";
  if (abs < 3600) return relative.format(Math.round(seconds / 60), "minute");
  if (abs < 86400) return relative.format(Math.round(seconds / 3600), "hour");
  if (abs < 86400 * 30) return relative.format(Math.round(seconds / 86400), "day");
  return fmtDate(d);
}
