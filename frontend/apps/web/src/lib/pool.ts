/**
 * ينفّذ عملية على كل عنصر بتوازٍ محدود (مثل الاطلاع على عشرات التنبيهات دفعة واحدة): أسرع كثيراً من التتابع
 * دون إغراق الخادم بمئات الطلبات المتزامنة (حد المعدل). يُرجع عدد ما نجح، ويرمي أول خطأ بعد انتهاء الكل.
 */
export async function forEachLimit<T>(items: readonly T[], limit: number, run: (item: T) => Promise<unknown>): Promise<number> {
  let next = 0;
  let done = 0;
  let firstError: unknown = null;
  const worker = async () => {
    while (next < items.length) {
      const item = items[next++]!;
      try {
        await run(item);
        done++;
      } catch (error) {
        firstError ??= error;
      }
    }
  };
  await Promise.all(Array.from({ length: Math.min(limit, items.length) }, worker));
  if (firstError) throw firstError;
  return done;
}
