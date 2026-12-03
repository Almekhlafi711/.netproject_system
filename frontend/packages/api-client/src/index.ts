// عميل الـ API المولَّد من العقد المحفوظ (F0.6). الدوال باسم الطريقة والمسار (GET /api/v1/org/branches ← getOrgBranches)،
// والأنواع بأسماء نماذج الخادم. src/generated يُنشأ بالأمر npm run api:generate (وآلياً بعد npm install) ولا يُعدَّل يدوياً.
export * from "./transport";
export * from "./generated/smartrep";
export * from "./generated/models";
