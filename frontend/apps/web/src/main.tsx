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
import { restoreSnapshot, startPersistence } from "./lib/offline";
import { initTheme } from "./lib/theme";
import { router } from "./router";
import { ToastViewport } from "./components/ui/toast";
import { DialogHost } from "./components/ui/confirm";
import "./index.css";

initTheme();

const queryClient = new QueryClient({
  defaultOptions: {
    queries: {
      staleTime: 30_000,
      // لا نعيد المحاولة عند أخطاء العميل (400-499): لن تنجح بالتكرار
      retry: (count, error) => !(error instanceof ApiError && error.status < 500) && count < 2,
    },
    // العمليات لا تنتظر عودة الاتصال صامتة: حارس الاتصال يرفضها فوراً برسالة واضحة (FR-41)
    mutations: { networkMode: "always" },
  },
});

function App() {
  const auth = useAuth();

  // عند تغير المستخدم (دخول، خروج، انتهاء الجلسة) نعيد تقييم حراسة المسارات فوراً
  useEffect(() => {
    void router.invalidate();
  }, [auth.user]);

  // آخر بيانات هذا المستخدم من النسخة المحلية (تظهر فوراً وتُحدَّث من الخادم)، ثم حفظ دوري لما يُحمَّل
  const userId = auth.user?.id;
  useEffect(() => {
    if (!userId) {
      queryClient.clear();
      return;
    }
    restoreSnapshot(queryClient, userId);
    return startPersistence(queryClient, () => auth.user);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [userId]);
  if (auth.isRestoring) {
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
  return <RouterProvider router={router} context={{ user: auth.user }} />;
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
