import { useEffect, useRef, useState } from "react";
import { RefreshCw, WifiOff } from "lucide-react";
import { probeServer, useOffline } from "../lib/offline";
import { fmtDateTime } from "../lib/format";
import { toast } from "./ui/toast";

/**
 * شريط «قراءة فقط» (FR-41، BR-20): يظهر تحت الرأس ما دام الخادم غير متاح، ويوضح أن المعروض آخر نسخة محفوظة
 * وأن العمليات متوقفة. يختفي وحده عند عودة الاتصال مع تنبيه قصير.
 */
export function OfflineBanner() {
  const { offline, savedAt, lastOnlineAt } = useOffline();
  const [checking, setChecking] = useState(false);
  const was = useRef(offline);

  useEffect(() => {
    if (was.current && !offline) toast.success("عاد الاتصال بالخادم", "تُحدَّث البيانات الآن، والعمليات متاحة من جديد.");
    was.current = offline;
  }, [offline]);

  if (!offline) return null;
  const since = savedAt ?? lastOnlineAt;

  return (
    <div role="status" className="no-print flex flex-wrap items-center gap-x-3 gap-y-1 border-b border-warning/30 bg-warning-soft px-4 py-2 text-sm text-warning">
      <WifiOff className="size-4 shrink-0" aria-hidden />
      <span className="font-bold">وضع القراءة فقط</span>
      <span className="text-fg/80">
        لا اتصال بالخادم. تُعرض آخر بيانات محفوظة ({fmtDateTime(since)})، والعمليات (بيع، تحصيل، حفظ، اعتماد) متوقفة حتى يعود الاتصال.
      </span>
      <button
        disabled={checking}
        onClick={async () => {
          setChecking(true);
          await probeServer();
          setChecking(false);
        }}
        className="ms-auto inline-flex items-center gap-1.5 rounded-lg px-2.5 py-1 text-xs font-semibold ring-1 ring-warning/40 hover:bg-warning/10 disabled:opacity-50"
      >
        <RefreshCw className={`size-3.5 ${checking ? "animate-spin" : ""}`} /> إعادة المحاولة
      </button>
    </div>
  );
}
