import { defineConfig } from "orval";
import { operationName, prepareContract } from "./contract";

/**
 * توليد عميل الـ API من العقد المحفوظ في المستودع (docs/api/openapi.json، F0.3)، لا من خادم يعمل (F0.6):
 *   npm run api:generate        (من مجلد frontend؛ ويجري آلياً بعد npm install / npm ci)
 * العقد يتغير مع الخادم في الـ commit نفسه (يحرسه اختبار)، فإعادة التوليد بعده تُظهر أثر أي تغيير خطأَ أنواع وقت البناء.
 * الملفات المولَّدة في src/generated لا تُرفع إلى المستودع ولا تُعدَّل يدوياً.
 */
export default defineConfig({
  smartrep: {
    input: {
      target: "../../../docs/api/openapi.json",
      override: { transformer: prepareContract },
    },
    output: {
      target: "src/generated/smartrep.ts",
      schemas: "src/generated/models",
      client: "fetch",
      mode: "split",
      clean: true,
      override: {
        // كل طلب يمر بعميل التطبيق (التوكن، التجديد، حارس الاتصال، ApiError) لا بـ fetch مباشرة
        mutator: { path: "src/transport.ts", name: "apiFetch" },
        // الدالة تعيد جسم الرد مباشرة؛ والرد غير الناجح يرمي ApiError من عميل التطبيق
        fetch: { includeHttpResponseReturnType: false },
        operationName: (_operation, route, verb) => operationName(verb, route),
      },
    },
  },
});
