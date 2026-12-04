import { fileURLToPath } from "node:url";
import { searchForWorkspaceRoot } from "vite";
import { defineConfig, mergeConfig } from "vitest/config";
import viteConfig from "./vite.config";

// اختبارات الواجهة تعمل على إعداد Vite نفسه (المسارات والإضافات) في بيئة متصفح محاكاة (jsdom)
export default mergeConfig(
  viteConfig,
  defineConfig({
    // اختبارات تطابق الواجهة بمصادرها خارج مساحتها، للاختبارات فقط: رموز الصلاحيات بالمصفوفة المعتمدة (docs/security)،
    // وأسماء فئات السياسات بفئاتها في الخادم (PolicyKeys.cs)
    server: {
      fs: {
        allow: [
          searchForWorkspaceRoot(process.cwd()),
          fileURLToPath(new URL("../../../docs", import.meta.url)),
          fileURLToPath(new URL("../../../backend/src/BuildingBlocks/SmartRep.SharedKernel/Policies", import.meta.url)),
        ],
      },
    },
    test: {
      environment: "jsdom",
      setupFiles: ["./src/test/setup.ts"],
      include: ["src/**/*.test.{ts,tsx}"],
      css: false,
    },
  }),
);
