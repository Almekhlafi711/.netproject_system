/**
 * تهيئة العقد المحفوظ (docs/api/openapi.json) قبل توليد العميل منه (F0.6). لا تغيّر العقد نفسه ولا سلوك الخادم.
 */

type Node = Record<string, unknown>;

const HTTP_METHODS = ["get", "put", "post", "delete", "patch", "head", "options", "trace"];

/** بادئة المسارات التي تُحذف من الأسماء: كل نقاط الواجهات تحتها. */
const API_PREFIX = "/api/v1/";

const pascal = (text: string) =>
  text
    .split(/[^A-Za-z0-9]+/)
    .filter(Boolean)
    .map((part) => part[0]!.toUpperCase() + part.slice(1))
    .join("");

/**
 * اسم الدالة من الطريقة والمسار، للعمليات كلها: `GET /api/v1/org/branches/{id}` ← `getOrgBranchesById`. يُعرف اسم الدالة
 * من النقطة دون بحث، ولا يتأثر بأن 52 عملية فقط من 232 لها `operationId` في الخادم.
 */
export function operationName(verb: string, route: string): string {
  const path = route.startsWith(API_PREFIX) ? route.slice(API_PREFIX.length) : route;
  const words = path
    .split("/")
    .filter(Boolean)
    .map((segment) => {
      const parameter = /^\$?\{(.+)\}$/.exec(segment);
      return parameter ? `By${pascal(parameter[1]!)}` : pascal(segment);
    });
  return verb.toLowerCase() + words.join("");
}

/**
 * الأرقام أرقام: الخادم يكتب كل رقم في ردوده رقماً، لكن العقد يصفه «رقماً أو نصاً» (`["integer", "string"]` مع `pattern`)
 * لأن قراءته تقبل النص أيضاً. فتصير الأنواع `number` لا `number | string`، وما ترسله الواجهات أرقام أصلاً.
 */
function numbersAsNumbers(node: unknown): void {
  if (Array.isArray(node)) {
    node.forEach(numbersAsNumbers);
    return;
  }

  if (node === null || typeof node !== "object") {
    return;
  }

  const schema = node as Node;
  const type = schema.type;
  if (Array.isArray(type) && type.includes("string") && (type.includes("integer") || type.includes("number"))) {
    const rest = type.filter((t) => t !== "string");
    schema.type = rest.length === 1 ? rest[0] : rest;
    delete schema.pattern;
  }

  Object.values(schema).forEach(numbersAsNumbers);
}

/** يفشل التوليد إن أعطت عمليتان الاسم نفسه، بدل أن تختفي إحداهما بصمت. */
function assertUniqueNames(spec: Node): void {
  const seen = new Map<string, string>();
  for (const [route, item] of Object.entries((spec.paths ?? {}) as Record<string, Node>)) {
    for (const verb of HTTP_METHODS.filter((m) => m in item)) {
      const name = operationName(verb, route);
      const operation = `${verb.toUpperCase()} ${route}`;
      const other = seen.get(name);
      if (other) {
        throw new Error(`اسم الدالة ${name} لعمليتين: ${other} و${operation}. غيّر أحد المسارين أو قاعدة التسمية في contract.ts.`);
      }
      seen.set(name, operation);
    }
  }
}

/** ما يُجرى على العقد قبل التوليد. */
export function prepareContract<T>(spec: T): T {
  assertUniqueNames(spec as Node);
  numbersAsNumbers(spec);
  return spec;
}
