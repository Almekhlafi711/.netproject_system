// فحص الشيفرة: قواعد TypeScript الموصى بها + قواعد الخطافات في React (استدعاء الخطاف في كل تصيير بالترتيب نفسه،
// واكتمال مصفوفات الاعتماد). التنسيق تتولاه .editorconfig والمحرر، فلا قواعد شكلية هنا.
import js from "@eslint/js";
import globals from "globals";
import reactHooks from "eslint-plugin-react-hooks";
import tseslint from "typescript-eslint";

export default tseslint.config(
  { ignores: ["dist", "coverage"] },
  {
    files: ["**/*.{ts,tsx}"],
    extends: [js.configs.recommended, ...tseslint.configs.recommended],
    languageOptions: { ecmaVersion: 2023, globals: globals.browser },
    plugins: { "react-hooks": reactHooks },
    rules: {
      "react-hooks/rules-of-hooks": "error",
      "react-hooks/exhaustive-deps": "warn",
      // المتغيرات المقصود تجاهلها تبدأ بشرطة سفلية (مثل _ في التفكيك)
      "@typescript-eslint/no-unused-vars": ["error", { argsIgnorePattern: "^_", varsIgnorePattern: "^_", caughtErrors: "none" }],
    },
  },
);
