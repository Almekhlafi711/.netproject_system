import { createRootRouteWithContext, createRoute, createRouter, Outlet, redirect } from "@tanstack/react-router";
import type { UserProfile } from "@smartrep/shared";
import { LoginPage } from "./pages/login-page";
import { HomePage } from "./pages/home-page";
import { AppShell } from "./components/app-shell";

/** ما يحتاجه كل مسار ليقرر: هل المستخدم مسجل؟ وما صلاحياته؟ */
export interface RouterContext {
  user: UserProfile | null;
}

const rootRoute = createRootRouteWithContext<RouterContext>()({
  component: Outlet,
});

const loginRoute = createRoute({
  getParentRoute: () => rootRoute,
  path: "/login",
  validateSearch: (search: Record<string, unknown>) => ({
    redirect: typeof search.redirect === "string" ? search.redirect : undefined,
  }),
  beforeLoad: ({ context }) => {
    if (context.user) throw redirect({ to: "/" });
  },
  component: LoginPage,
});

/**
 * المسار الأب لكل الشاشات المحمية: إن لم يكن هناك مستخدم يُحوَّل لصفحة الدخول مع حفظ الوجهة.
 * (هذا لتجربة المستخدم فقط؛ الحماية الفعلية في الخادم الذي يرفض أي طلب بلا توكن صالح.)
 */
const appRoute = createRoute({
  getParentRoute: () => rootRoute,
  id: "app",
  beforeLoad: ({ context, location }) => {
    if (!context.user) throw redirect({ to: "/login", search: { redirect: location.href } });
  },
  component: AppShell,
});

const homeRoute = createRoute({
  getParentRoute: () => appRoute,
  path: "/",
  component: HomePage,
});

const routeTree = rootRoute.addChildren([loginRoute, appRoute.addChildren([homeRoute])]);

export const router = createRouter({
  routeTree,
  context: { user: null },
  defaultPreload: "intent",
});

declare module "@tanstack/react-router" {
  interface Register {
    router: typeof router;
  }
}
