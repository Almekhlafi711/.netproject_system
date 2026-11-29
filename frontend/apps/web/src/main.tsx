 import { StrictMode, useEffect } from "react";
import { createRoot } from "react-dom/client";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { RouterProvider } from "@tanstack/react-router";
import { ApiError } from "@smartrep/shared";
// خط Cairo محلياً (لا اعتماد على خوادم خارجية؛ أسرع وأكثر خصوصية ويعمل في الشبكات المغلقة)
import "@fontsource/cairo/arabic-400.css";
import "@fontsource/cairo/arabic-500.css";
import "@fontsource/cairo/arabic-600.css";
import "@fontsource/cairo/arabic-700.css";
import "@fontsource/cairo/latin-400.css";
import "@fontsource/cairo/latin-700.css";
import { AuthProvider, useAuth } from "./lib/auth";
import { purgeLegacyOfflineData, useOffline } from "./lib/connection";
import { initTheme } from "./lib/theme";
import { router } from "./router";
import { ToastViewport } from "./components/ui/toast";
import { DialogHost } from "./components/ui/confirm";
import { ConnectionGate } from "./components/connection-gate";
import "./index.css";

initTheme();
// لا بيانات عمل على الجهاز (ADR-0005): نمحو ما قد تكون الإصدارات السابقة حفظته للعمل دون اتصال
purgeLegacyOfflineData();

const queryClient = new QueryClient({
  defaultOptions: {
    queries: {
      staleTime: 30_000,
      // لا نعيد المحاولة عند أخطاء العميل (400-499): لن تنجح بالتكرار
      retry: (count, error) => !(error instanceof ApiError && error.status < 500) && count < 2,
    },
    // العمليات لا تنتظر عودة الاتصال صامتة: حارس الاتصال يرفضها فوراً (ADR-0005)
    mutations: { networkMode: "always" },
  },
});

function App() {
  const auth = useAuth();

  // عند تغير المستخدم (دخول، خروج، انتهاء الجلسة) نعيد تقييم حراسة المسارات فوراً
  useEffect(() => {
    void router.invalidate();
  }, [auth.user]);

  // الخروج أو انتهاء الجلسة يفرغ ذاكرة البيانات فوراً، فلا يرى المستخدم التالي على الجهاز شيئاً من سابقه
  const userId = auth.user?.id;
  useEffect(() => {
    if (!userId) queryClient.clear();
  }, [userId]);

  // لا منصة دون اتصال (ADR-0005)، لأي مستخدم وأي دور، قبل الدخول أو بعده. التطبيق يُخفى ويُعطَّل كله خلف الحاجب
  // ولا يُفكَّك، فيستمر التقاط مواقع رحلة المندوب المفتوحة في الذاكرة ويُرسل عند العودة (دقة المسافة وتكلفتها)
  const offline = useOffline();
  if (auth.isRestoring && !offline) {
    return (
      <div className="grid h-full place-items-center">
        <div className="flex flex-col items-center gap-3 text-muted">
          <span className="grid size-12 animate-pulse place-items-center rounded-2xl bg-primary text-xl font-black text-accent">S</span>
          <span className="text-sm">جارٍ التحميل…</span>
        </div>
      </div>
    );
  }
  // نمرر المستخدم الحالي للموجّه في كل عرض، فتعيد المسارات تقييم الحماية عند الدخول والخروج
  return (
    <>
      {!auth.isRestoring && (
        <div className="contents" hidden={offline} inert={offline} aria-hidden={offline}>
          <RouterProvider router={router} context={{ user: auth.user }} />
        </div>
      )}
      {offline && <ConnectionGate />}
    </>
  );
}

createRoot(document.getElementById("root")!).render(
  <StrictMode>
    <QueryClientProvider client={queryClient}>
      <AuthProvider>
        <App />
        <ToastViewport />
        <DialogHost />
      </AuthProvider>
    </QueryClientProvider>
  </StrictMode>,
);
