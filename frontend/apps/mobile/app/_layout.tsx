import { useEffect, useState } from "react";
import { I18nManager } from "react-native";
import { Stack, useRouter, useSegments } from "expo-router";
import type { UserProfile } from "@smartrep/shared";
import { api, onSessionChange } from "../src/session";

// الواجهة عربية من اليمين لليسار (NFR-14)
I18nManager.allowRTL(true);
I18nManager.forceRTL(true);

/**
 * الإطار الجذري: يستعيد الجلسة من التخزين الآمن عند فتح التطبيق،
 * ويوجّه المستخدم لشاشة الدخول أو الشاشة الرئيسية حسب حالته.
 */
export default function RootLayout() {
  const [user, setUser] = useState<UserProfile | null>(null);
  const [ready, setReady] = useState(false);
  const segments = useSegments();
  const router = useRouter();

  useEffect(() => onSessionChange((auth) => setUser(auth?.user ?? null)), []);

  useEffect(() => {
    // تجديد صامت بتوكن التجديد المحفوظ؛ إن فشل (منتهٍ أو أُبطل) يظهر الدخول
    api.refreshSession().finally(() => setReady(true));
  }, []);

  useEffect(() => {
    if (!ready) return;
    const onLogin = segments[0] === "login";
    if (!user && !onLogin) router.replace("/login");
    if (user && onLogin) router.replace("/");
  }, [ready, user, segments, router]);

  return <Stack screenOptions={{ headerTitleAlign: "center" }} />;
}
