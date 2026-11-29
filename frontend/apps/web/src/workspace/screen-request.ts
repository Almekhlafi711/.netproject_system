import { useEffect, useLayoutEffect, useRef } from "react";

/**
 * طلب موجّه إلى شاشة من خارجها: «افتح محادثة فلان»، «اعرض المستند كذا»، «أنشئ سجلاً جديداً».
 * الشاشة قد لا تكون مركّبة لحظة الطلب (تبويبها يُفتح للتو)، لذلك يُحفظ الطلب حتى تلتقطه عند تركيبها،
 * وإن كانت مركّبة أصلاً يصلها فوراً عبر حدث في النافذة.
 *
 *   const recordRequest = createScreenRequest<string>("open-record");
 *   recordRequest.request(id);                       // من أي مكان
 *   recordRequest.useHandler((id) => setOpenId(id)); // داخل الشاشة
 */
export function createScreenRequest<T>(name: string) {
  const eventName = `smartrep:${name}`;
  let pending: { value: T } | null = null;

  return {
    request(value: T) {
      pending = { value };
      window.dispatchEvent(new Event(eventName));
    },

    useHandler(handler: (value: T) => void) {
      const latest = useRef(handler);
      useLayoutEffect(() => {
        latest.current = handler;
      });

      useEffect(() => {
        const take = () => {
          if (!pending) return;
          const { value } = pending;
          pending = null;
          latest.current(value);
        };
        take();
        window.addEventListener(eventName, take);
        return () => window.removeEventListener(eventName, take);
      }, []);
    },
  };
}
