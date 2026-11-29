import { useEffect, useState } from "react";
import { useForm } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { z } from "zod";
import { useNavigate, useSearch } from "@tanstack/react-router";
import {
  Archive, BarChart3, Cpu, Crown, Eye, EyeOff, Landmark, Loader2, LockKeyhole, MapPinned, Navigation, Settings2, ShieldCheck, TrendingUp, Users, Warehouse,
  Zap, type LucideIcon,
} from "lucide-react";
import { api } from "../lib/api";
import { errorMessage } from "@smartrep/shared";
import { useAuth } from "../lib/auth";
import { Button } from "../components/ui/button";
import { Field, TextInput } from "../components/ui/fields";
import { stagger } from "../components/ui/motion";

// قواعد التحقق في الواجهة لراحة المستخدم فقط؛ الخادم يعيد التحقق دائماً
const schema = z.object({
  userName: z.string().trim().min(1, "اسم المستخدم مطلوب"),
  password: z.string().min(1, "كلمة المرور مطلوبة"),
});

type LoginForm = z.infer<typeof schema>;

const features = [
  { icon: MapPinned, title: "تتبع ميداني", desc: "تحقق جغرافي من الزيارات ومتابعة لحظية" },
  { icon: TrendingUp, title: "ربحية حقيقية", desc: "صافي ربح كل مندوب وموزع لحظة البيع" },
  { icon: Archive, title: "أرشيف مؤسسي", desc: "نسخ موثقة لا تُحذف ولا تُعدَّل" },
  { icon: ShieldCheck, title: "حوكمة وأمان", desc: "فصل مهام، سجل تدقيق، ونطاق بيانات" },
];

interface DemoAccount { userName: string; fullName: string; role: string; roleName: string; scopeLevel: number }

// ترتيب الأدوار وهويتها البصرية في لوحة الدخول السريع (من الإدارة العليا إلى الميدان ثم الأنظمة)
const roleMeta: Record<string, { group: string; icon: LucideIcon; color: string; order: number }> = {
  GeneralManager: { group: "الإدارة", icon: Crown, color: "#7c3aed", order: 1 },
  FinanceManager: { group: "الإدارة", icon: Landmark, color: "#0f766e", order: 2 },
  SalesManager: { group: "الإدارة", icon: BarChart3, color: "#be123c", order: 3 },
  FieldSupervisor: { group: "الإشراف الميداني", icon: Users, color: "#0891b2", order: 4 },
  SalesRep: { group: "المناديب", icon: Navigation, color: "#16a34a", order: 5 },
  WarehouseKeeper: { group: "المستودع", icon: Warehouse, color: "#b45309", order: 6 },
  SystemAdmin: { group: "إدارة الأنظمة", icon: Settings2, color: "#475569", order: 7 },
  ItAdmin: { group: "إدارة الأنظمة", icon: Cpu, color: "#64748b", order: 8 },
};

export function LoginPage() {
  const { login, loginAs, user } = useAuth();
  const [accounts, setAccounts] = useState<DemoAccount[]>([]);
  const [entering, setEntering] = useState<string | null>(null);
  const { register, handleSubmit, setFocus, formState: { errors, isSubmitting } } = useForm<LoginForm>({ resolver: zodResolver(schema) });

  // حسابات العرض: تظهر فقط إن فعّلها الخادم (بيئة التطوير)، وإلا يرد 404 فلا تظهر اللوحة
  useEffect(() => {
    // التركيز على اسم المستخدم فقط حين لا توجد لوحة عرض (وإلا يقفز التمرير بعيداً عن الحسابات)
    api.get<DemoAccount[]>("/api/v1/auth/demo-accounts")
      .then((list) => { setAccounts(list); if (!list.length) setFocus("userName"); })
      .catch(() => { setAccounts([]); setFocus("userName"); });
  }, [setFocus]);

  const enterAs = async (userName: string) => {
    setServerError(null);
    setEntering(userName);
    try {
      await loginAs(userName);
    } catch (error) {
      setServerError(errorMessage(error));
      setEntering(null);
    }
  };
  const navigate = useNavigate();
  const { redirect } = useSearch({ from: "/login" });
  const [serverError, setServerError] = useState<string | null>(null);
  const [showPassword, setShowPassword] = useState(false);


  // الانتقال بعد أن يصل المستخدم الجديد فعلاً إلى سياق الموجّه، لا فور انتهاء طلب الدخول
  // (وإلا يرى حارس المسار المستخدم القديم «غير مسجل» فيعيدنا لصفحة الدخول)
  useEffect(() => {
    if (user) void navigate({ to: redirect ?? "/" });
  }, [user, navigate, redirect]);

  const onSubmit = handleSubmit(async ({ userName, password }) => {
    setServerError(null);
    try {
      await login(userName, password);
    } catch (error) {
      // رسالة الخادم العربية كما هي (مثل: «تم قفل الحساب مؤقتاً بسبب تكرار المحاولات الفاشلة»)
      setServerError(errorMessage(error));
    }
  });

  return (
    <main className="grid grid-cols-1 min-h-full lg:grid-cols-[1fr_minmax(440px,600px)]">
      {/* الجانب التعريفي */}
      <section className="relative hidden overflow-hidden bg-gradient-to-bl from-header via-header-2 to-header p-12 text-white lg:flex lg:flex-col">
        {/* خلفية حية: دوائر ضوء تتحرك ببطء فوق شبكة نقاط خفيفة */}
        <div className="absolute inset-0 opacity-[0.07] [background-image:radial-gradient(white_1px,transparent_1px)] [background-size:22px_22px]" aria-hidden />
        <div className="animate-float absolute -end-24 -top-24 size-96 rounded-full bg-accent/15 blur-3xl" aria-hidden />
        <div className="animate-float absolute -bottom-32 -start-16 size-[28rem] rounded-full bg-[var(--sr-section-comms)]/15 blur-3xl" style={{ animationDelay: "-6s" }} aria-hidden />
        <div className="animate-float absolute start-1/3 top-1/3 size-72 rounded-full bg-[var(--sr-section-archive)]/10 blur-3xl" style={{ animationDelay: "-11s" }} aria-hidden />
        <div className="relative flex items-center gap-3">
          <span className="grid size-11 place-items-center rounded-xl bg-white/10 text-xl font-black text-accent ring-1 ring-white/20">S</span>
          <span className="text-xl font-bold">SmartRep</span>
        </div>
        <div className="animate-in relative my-auto max-w-lg">
          <h1 className="text-4xl font-bold leading-snug">المنصة الذكية لإدارة وتتبع المناديب وتحليل الربحية</h1>
          <p className="mt-4 text-lg leading-8 text-white/70">لا تقيّم مناديبك بحجم مبيعاتهم فقط؛ اعرف صافي ربح كل مندوب وموزع ووكيل لحظة وقوع كل عملية.</p>
          <ul className="mt-10 grid grid-cols-2 gap-4">
            {features.map(({ icon: Icon, title, desc }, i) => (
              <li key={title} style={stagger(i + 2)} className="stagger group rounded-xl bg-white/[0.06] p-4 ring-1 ring-white/10 backdrop-blur-sm transition hover:-translate-y-1 hover:bg-white/[0.1]">
                <Icon className="size-5 text-accent transition-transform duration-300 group-hover:scale-125" aria-hidden />
                <p className="mt-2 font-semibold">{title}</p>
                <p className="mt-0.5 text-xs leading-5 text-white/60">{desc}</p>
              </li>
            ))}
          </ul>
        </div>
        <p className="relative text-xs text-white/40">© {new Date().getFullYear()} SmartRep · مشروع تخرج</p>
      </section>

      {/* نموذج الدخول */}
      {/* my-auto بدل justify-center: التوسيط مع التمرير يقص أعلى المحتوى حين يطول */}
      <section className="flex flex-col items-center overflow-y-auto bg-surface p-6 sm:p-10 lg:max-h-screen">
        <div className="my-auto flex w-full flex-col items-center gap-8">
        {accounts.length > 0 && <QuickLogin accounts={accounts} entering={entering} onEnter={(u) => void enterAs(u)} />}
        <form onSubmit={onSubmit} noValidate className="animate-scale-in w-full max-w-sm space-y-6">
          <header className="space-y-2">
            <span className="grid size-12 place-items-center rounded-2xl bg-primary-soft text-primary"><LockKeyhole className="size-6" /></span>
            <h2 className="text-2xl font-bold">تسجيل الدخول</h2>
            <p className="text-sm text-muted">أدخل بيانات حسابك للمتابعة.</p>
          </header>

          {serverError && (
            <p key={serverError} role="alert" className="shake rounded-xl bg-danger-soft p-3 text-sm font-medium text-danger">{serverError}</p>
          )}

          <Field label="اسم المستخدم" error={errors.userName?.message}>
            <TextInput {...register("userName")} autoComplete="username" dir="ltr" className="h-11" />
          </Field>

          <Field label="كلمة المرور" error={errors.password?.message}>
            <div className="relative">
              <TextInput {...register("password")} type={showPassword ? "text" : "password"} autoComplete="current-password" dir="ltr" className="h-11 pe-10" />
              <button type="button" onClick={() => setShowPassword((v) => !v)} aria-label={showPassword ? "إخفاء كلمة المرور" : "إظهار كلمة المرور"}
                className="absolute end-2 top-1/2 -translate-y-1/2 rounded p-1.5 text-faint hover:text-fg">
                {showPassword ? <EyeOff className="size-4" /> : <Eye className="size-4" />}
              </button>
            </div>
          </Field>

          <Button type="submit" variant="primary" loading={isSubmitting} className="h-11 w-full">
            {isSubmitting ? "جارٍ الدخول…" : "دخول"}
          </Button>

          <p className="flex items-center justify-center gap-1.5 text-xs text-faint">
            <ShieldCheck className="size-3.5" /> اتصال مشفّر · الحساب يُقفل مؤقتاً بعد 5 محاولات فاشلة
          </p>
        </form>
        </div>
      </section>
    </main>
  );
}

/**
 * لوحة الدخول السريع (بيئة العرض): كل الحسابات مجمّعة حسب الدور، ونقرة واحدة تدخل بالحساب.
 * لا كلمة مرور في الواجهة إطلاقاً؛ الخادم وحده يصدر الجلسة، وفقط حين يُفعَّل هذا الوضع في بيئة التطوير.
 */
function QuickLogin({ accounts, entering, onEnter }: { accounts: DemoAccount[]; entering: string | null; onEnter: (userName: string) => void }) {
  const sorted = [...accounts].sort((a, b) => (roleMeta[a.role]?.order ?? 99) - (roleMeta[b.role]?.order ?? 99) || a.userName.localeCompare(b.userName));
  const groups = sorted.reduce<Record<string, DemoAccount[]>>((acc, a) => {
    const g = roleMeta[a.role]?.group ?? "أخرى";
    (acc[g] ??= []).push(a);
    return acc;
  }, {});

  return (
    <div className="animate-in w-full max-w-xl">
      <div className="mb-3 flex items-center justify-between gap-3">
        <div>
          <h2 className="flex items-center gap-2 text-lg font-bold"><Zap className="size-5 text-accent" />دخول سريع بحسابات العرض</h2>
          <p className="text-xs text-muted">اختر أي مستخدم للدخول مباشرة ورؤية النظام بصلاحياته ونطاق بياناته.</p>
        </div>
        <span className="shrink-0 rounded-full bg-warning-soft px-2.5 py-1 text-[11px] font-bold text-warning">بيئة العرض فقط</span>
      </div>
      <div className="space-y-3">
        {Object.entries(groups).map(([group, list], gi) => (
          <div key={group}>
            <p className="mb-1.5 text-[11px] font-bold text-faint">{group}</p>
            <div className="grid grid-cols-1 gap-2 sm:grid-cols-2">
              {list.map((a, i) => {
                const meta = roleMeta[a.role] ?? { icon: Users, color: "var(--sr-primary)" };
                const busy = entering === a.userName;
                return (
                  <button key={a.userName} type="button" disabled={!!entering} onClick={() => onEnter(a.userName)} style={stagger(gi * 2 + i)}
                    className="stagger group flex items-center gap-3 rounded-xl bg-surface p-2.5 text-start ring-1 ring-line transition hover:-translate-y-0.5 hover:shadow-card hover:ring-2 disabled:cursor-wait disabled:opacity-60"
                    onMouseEnter={(e) => (e.currentTarget.style.setProperty("--tw-ring-color", meta.color))}
                    onMouseLeave={(e) => e.currentTarget.style.removeProperty("--tw-ring-color")}>
                    <span className="grid size-10 shrink-0 place-items-center rounded-xl text-white shadow-sm" style={{ background: meta.color }}>
                      {busy ? <Loader2 className="size-5 animate-spin" /> : <meta.icon className="size-5" />}
                    </span>
                    <span className="min-w-0 flex-1">
                      <span className="block truncate text-sm font-bold">{a.fullName}</span>
                      <span className="flex items-center justify-between gap-2 text-[11px]">
                        <span className="truncate text-muted">{a.roleName}</span>
                        <span dir="ltr" className="whitespace-nowrap shrink-0 font-mono text-faint">{a.userName}</span>
                      </span>
                    </span>
                  </button>
                );
              })}
            </div>
          </div>
        ))}
      </div>
      <div className="mt-6 flex items-center gap-3 text-xs text-faint"><span className="h-px flex-1 bg-line" />أو الدخول بكلمة المرور<span className="h-px flex-1 bg-line" /></div>
    </div>
  );
}
