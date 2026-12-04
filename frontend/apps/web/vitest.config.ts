import { fileURLToPath } from "node:url";
import { searchForWorkspaceRoot } from "vite";
import { defineConfig, mergeConfig } from "vitest/config";
import viteConfig from "./vite.config";

// اختبارات الواجهة تعمل على إعداد Vite نفسه (المسارات والإضافات) في بيئة متصفح محاكاة (jsdom)
export default mergeConfig(
  viteConfig,
  defineConfig({
    // اختبار يطابق رموز الصلاحيات في الواجهة بالمصفوفة المعتمدة يقرأ docs/security (خارج مساحة الواجهة)، للاختبارات فقط
    server: { fs: { allow: [searchForWorkspaceRoot(process.cwd()), fileURLToPath(new URL("../../../docs", import.meta.url))] } },
    test: {
      environment: "jsdom",
      setupFiles: ["./src/test/setup.ts"],
      include: ["src/**/*.test.{ts,tsx}"],
      css: false,
    },
  }),
);
