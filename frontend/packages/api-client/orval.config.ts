import { defineConfig } from "orval";

/**
 * توليد عميل الـ API من وصف OpenAPI للخادم.
 * الخطوات: شغّل الخادم (dotnet run) ثم من مجلد frontend:  npm run api:generate
 * يُعاد التوليد بعد أي تغيير في نقاط الـ API، فيظهر أي اختلاف كخطأ TypeScript وقت البناء لا وقت التشغيل.
 */
export default defineConfig({
  smartrep: {
    input: {
      target: process.env.SMARTREP_OPENAPI_URL ?? "http://localhost:5101/openapi/v1.json",
    },
    output: {
      target: "src/generated/smartrep.ts",
      schemas: "src/generated/models",
      client: "fetch",
      mode: "tags-split",
      clean: true,
      prettier: false,
    },
  },
});
