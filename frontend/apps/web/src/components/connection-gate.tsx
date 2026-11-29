import { useState } from "react";
import { RefreshCw, WifiOff } from "lucide-react";
import { probeServer } from "../lib/connection";

/**
 * حاجب الاتصال (ADR-0005): شاشة كاملة تحل محل المنصة ما دام الخادم غير متاح، لأي مستخدم وأي دور، وقبل الدخول أو
 * بعده. لا تعرض أي بيانات، ولا تسمح بأي تنقل أو عملية. يُفحص الخادم تلقائياً كل بضع ثوانٍ، وتختفي وحدها عند عودته.
 */
export function ConnectionGate() {
  const [checking, setChecking] = useState(false);

  return (
    <div role="alertdialog" aria-modal="true" aria-labelledby="connection-gate-title" aria-describedby="connection-gate-text"
      className="fixed inset-0 z-[100] grid place-items-center bg-canvas p-6">
      <div className="flex max-w-md flex-col items-center gap-4 text-center">
        <span className="grid size-16 place-items-center rounded-2xl bg-danger-soft text-danger">
          <WifiOff className="size-8" aria-hidden />
        </span>
        <h1 id="connection-gate-title" className="text-xl font-bold text-fg">لا يوجد اتصال بالخادم</h1>
        <p id="connection-gate-text" className="text-sm leading-relaxed text-muted">
          المنصة تعمل بالاتصال فقط، ولا تُعرض أي بيانات ولا تُنفَّذ أي عملية دونه. تُعاد المحاولة تلقائياً، وتعود المنصة
          وحدها فور عودة الاتصال.
        </p>
        <button
          type="button"
          disabled={checking}
          onClick={async () => {
            setChecking(true);
            await probeServer();
            setChecking(false);
          }}
          className="inline-flex items-center gap-2 rounded-lg bg-primary px-4 py-2 text-sm font-semibold text-primary-fg hover:opacity-90 disabled:opacity-60"
        >
          <RefreshCw className={`size-4 ${checking ? "animate-spin" : ""}`} aria-hidden /> إعادة المحاولة الآن
        </button>
      </div>
    </div>
  );
}
