import { useState, type ReactNode } from "react";
import { useAction } from "../../lib/use-action";
import { Check, Eye, EyeOff, HardDrive, KeyRound, Keyboard, Monitor, Moon, Palette, ShieldCheck, Sun, Trash2, UserRound, X } from "lucide-react";
import { api } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { fmtDateTime } from "../../lib/format";
import { clearSnapshot } from "../../lib/offline";
import { useTheme, type ThemeChoice } from "../../lib/theme";
import { Shortcuts } from "../../workspace/shortcuts";
import { Section } from "../../components/ui/detail";
import { Button } from "../../components/ui/button";
import { Badge, Field, TextInput } from "../../components/ui/fields";
import { PageHeader } from "../../components/ui/page-header";
import { toast } from "../../components/ui/toast";
import { scopeInfo } from "../admin/identity-api";

// ============================================================================
// الإعدادات الشخصية (لكل المستخدمين): الملف الشخصي ونطاق البيانات، والمظهر، وتغيير كلمة المرور بقواعد الخادم نفسها،
// والبيانات المحفوظة على هذا الجهاز للقراءة دون اتصال، واختصارات لوحة المفاتيح.
// ============================================================================

const roleNames: Record<string, string> = {
  SalesRep: "مندوب المبيعات", FieldSupervisor: "المشرف الميداني", SalesManager: "مدير المبيعات", FinanceManager: "المدير المالي",
  WarehouseKeeper: "أمين المستودع", GeneralManager: "المدير العام", SystemAdmin: "مسؤول النظام", ItAdmin: "مسؤول التقنية",
};

const themes: { value: ThemeChoice; label: string; icon: ReactNode }[] = [
  { value: "system", label: "حسب النظام", icon: <Monitor className="size-5" /> },
  { value: "light", label: "فاتح", icon: <Sun className="size-5" /> },
  { value: "dark", label: "داكن", icon: <Moon className="size-5" /> },
];

const shortcutNames: Partial<Record<keyof typeof Shortcuts, string>> = {
  commandPalette: "البحث الشامل والانتقال لأي شاشة", new: "مستند جديد", save: "حفظ", search: "بحث", lookup: "نافذة الاستعلام", print: "طباعة",
  closeTab: "إغلاق التبويب", nextTab: "التبويب التالي", prevTab: "التبويب السابق", escape: "إغلاق النافذة",
};

/** قواعد كلمة المرور كما يفرضها الخادم (Identity): تُعرض حية أثناء الكتابة. */
function passwordRules(next: string, current: string) {
  return [
    { ok: next.length >= 10, label: "10 أحرف على الأقل" },
    { ok: /\d/.test(next), label: "رقم واحد على الأقل" },
    { ok: /[a-z]/.test(next), label: "حرف إنجليزي صغير واحد على الأقل" },
    { ok: new Set(next).size >= 4, label: "4 محارف مختلفة على الأقل" },
    { ok: !!next && next !== current, label: "تختلف عن الحالية" },
  ];
}

export function SettingsScreen() {
  const { user, logout } = useAuth();
  const theme = useTheme();
  const [current, setCurrent] = useState("");
  const [next, setNext] = useState("");
  const [confirm, setConfirm] = useState("");
  const [show, setShow] = useState(false);
  const [savedAt, setSavedAt] = useState<number | null>(() => {
    try {
      const raw = localStorage.getItem("smartrep.offline.v1");
      return raw ? (JSON.parse(raw) as { savedAt: number }).savedAt : null;
    } catch {
      return null;
    }
  });

  const rules = passwordRules(next, current);
  const valid = rules.every((r) => r.ok) && next === confirm && !!current;

  const change = useAction({
    run: () => api.post<void>("/api/v1/auth/change-password", { currentPassword: current, newPassword: next }),
    failure: "لم تُغيَّر كلمة المرور",
    onSuccess: () => {
      // تغيير كلمة المرور يبطل كل الجلسات (بصمة الأمان)، فنخرج ليدخل المستخدم بكلمته الجديدة
      toast.success("تم تغيير كلمة المرور", "سجّل الدخول من جديد بكلمة المرور الجديدة.");
      setTimeout(() => void logout(), 1500);
    },
  });

  if (!user) return null;
  const scope = scopeInfo[user.scopeLevel];

  return (
    <section className="space-y-5">
      <PageHeader title="الإعدادات" icon={<UserRound className="size-6" />} breadcrumb={["الإعدادات"]} subtitle="ملفك الشخصي، والمظهر، وكلمة المرور، والبيانات المحفوظة على هذا الجهاز." />

      {user.mustChangePassword && (
        <div role="alert" className="flex items-center gap-3 rounded-xl bg-warning-soft px-4 py-3 text-sm text-warning ring-1 ring-warning/30">
          <KeyRound className="size-5 shrink-0" />
          <span><b>كلمة مرورك مؤقتة</b> عيّنها مسؤول النظام. غيّرها الآن لحماية حسابك.</span>
        </div>
      )}

      <div className="grid grid-cols-1 gap-5 lg:grid-cols-2">
        <Section card icon={<UserRound className="size-5" />} title="الملف الشخصي" hint="تُدار هذه البيانات من مسؤول النظام.">
          <dl className="grid grid-cols-[8rem_1fr] gap-y-2.5 text-sm">
            <dt className="text-muted">الاسم</dt><dd className="font-semibold">{user.fullName}</dd>
            <dt className="text-muted">اسم الدخول</dt><dd dir="ltr" className="text-end font-mono">{user.userName}</dd>
            <dt className="text-muted">الدور</dt>
            <dd className="flex flex-wrap gap-1.5">{user.roles.map((r) => <Badge key={r} tone="blue">{roleNames[r] ?? r}</Badge>)}</dd>
            <dt className="text-muted">نطاق البيانات</dt><dd>{scope?.label ?? user.scopeLevel} <span className="text-xs text-faint">— {scope?.hint}</span></dd>
            <dt className="text-muted">الصلاحيات</dt><dd className="tabular-nums">{user.permissions.length} صلاحية</dd>
          </dl>
        </Section>

        <Section card icon={<Palette className="size-5" />} title="المظهر" hint="يُحفظ على هذا المتصفح فقط.">
          <div role="radiogroup" aria-label="المظهر" className="grid grid-cols-3 gap-3">
            {themes.map((t) => {
              const on = theme.choice === t.value;
              return (
                <button key={t.value} role="radio" aria-checked={on} onClick={() => theme.set(t.value)}
                  className={`lift flex flex-col items-center gap-2 rounded-xl px-3 py-4 text-sm ring-1 transition ${on ? "bg-primary-soft font-semibold text-primary ring-primary" : "ring-line hover:bg-surface-alt"}`}>
                  {t.icon} {t.label}
                </button>
              );
            })}
          </div>
        </Section>

        <Section card icon={<ShieldCheck className="size-5" />} title="تغيير كلمة المرور" hint="بعد التغيير تُغلق جلساتك على كل الأجهزة وتدخل من جديد.">
          <form className="space-y-3" onSubmit={(e) => { e.preventDefault(); if (valid) change.mutate(); }}>
            <Field label="كلمة المرور الحالية" required>
              <TextInput type={show ? "text" : "password"} value={current} onChange={(e) => setCurrent(e.target.value)} autoComplete="current-password" dir="ltr" />
            </Field>
            <Field label="كلمة المرور الجديدة" required>
              <div className="relative">
                <TextInput type={show ? "text" : "password"} value={next} onChange={(e) => setNext(e.target.value)} autoComplete="new-password" dir="ltr" className="!pe-10" />
                <button type="button" onClick={() => setShow((v) => !v)} aria-label={show ? "إخفاء" : "إظهار"} className="absolute inset-y-0 end-2 grid place-items-center text-muted hover:text-fg">
                  {show ? <EyeOff className="size-4" /> : <Eye className="size-4" />}
                </button>
              </div>
            </Field>
            <Field label="تأكيد كلمة المرور الجديدة" required error={confirm && confirm !== next ? "غير مطابقة" : undefined}>
              <TextInput type={show ? "text" : "password"} value={confirm} onChange={(e) => setConfirm(e.target.value)} autoComplete="new-password" dir="ltr" />
            </Field>
            <ul className="grid grid-cols-1 gap-1 text-xs sm:grid-cols-2">
              {rules.map((r) => (
                <li key={r.label} className={`flex items-center gap-1.5 ${r.ok ? "text-success" : "text-muted"}`}>
                  {r.ok ? <Check className="size-3.5" /> : <X className="size-3.5" />} {r.label}
                </li>
              ))}
            </ul>
            <Button type="submit" variant="primary" icon={<KeyRound className="size-4" />} disabled={!valid} loading={change.isPending}>تغيير كلمة المرور</Button>
          </form>
        </Section>

        <div className="space-y-5">
          <Section card icon={<HardDrive className="size-5" />} title="البيانات على هذا الجهاز" hint="آخر نسخة من الشاشات التي فتحتها، لعرضها قراءة فقط عند انقطاع الاتصال. تُمحى عند تسجيل الخروج.">
            <div className="flex flex-wrap items-center justify-between gap-3">
              <p className="text-sm">{savedAt ? <>آخر حفظ: <b className="tabular-nums">{fmtDateTime(savedAt)}</b></> : <span className="text-muted">لا نسخة محفوظة.</span>}</p>
              <Button variant="danger" icon={<Trash2 className="size-4" />} disabled={!savedAt}
                onClick={() => { clearSnapshot(); setSavedAt(null); toast.success("مُسحت البيانات المحفوظة على هذا الجهاز"); }}>مسح</Button>
            </div>
          </Section>

          <Section card icon={<Keyboard className="size-5" />} title="اختصارات لوحة المفاتيح">
            <ul className="divide-y divide-line text-sm">
              {(Object.keys(shortcutNames) as (keyof typeof Shortcuts)[]).map((k) => (
                <li key={k} className="flex items-center justify-between py-1.5">
                  <span>{shortcutNames[k]}</span>
                  <kbd dir="ltr" className="rounded-md bg-surface-alt px-2 py-0.5 font-mono text-xs ring-1 ring-line">{Shortcuts[k]}</kbd>
                </li>
              ))}
            </ul>
          </Section>
        </div>
      </div>
    </section>
  );
}
