import { useEffect, useRef, useState, type CSSProperties } from "react";
import { fmtNumber } from "../../lib/format";

/**
 * رقم يعدّ تصاعدياً عند ظهوره أو تغيّره (Count-up). يمنح المؤشرات إحساساً بالحياة،
 * ويحترم «تقليل الحركة» فيظهر الرقم مباشرة.
 */
export function CountUp({ value, duration = 500 }: { value: number; duration?: number }) {
  const [shown, setShown] = useState(0);
  const from = useRef(0);

  useEffect(() => {
    const reduce = window.matchMedia("(prefers-reduced-motion: reduce)").matches;
    if (reduce) {
      setShown(value);
      from.current = value;
      return;
    }

    const start = performance.now();
    const initial = from.current;
    let frame = 0;
    const tick = (now: number) => {
      const t = Math.min(1, (now - start) / duration);
      const eased = 1 - Math.pow(1 - t, 3); // تباطؤ في النهاية
      setShown(Math.round(initial + (value - initial) * eased));
      if (t < 1) frame = requestAnimationFrame(tick);
      else from.current = value;
    };
    frame = requestAnimationFrame(tick);
    return () => cancelAnimationFrame(frame);
  }, [value, duration]);

  return <span className="tabular-nums">{fmtNumber(shown, 0)}</span>;
}

/** هيكل تحميل متلألئ (بدل نص «جارٍ التحميل»): يحافظ على شكل الصفحة فلا تقفز عند وصول البيانات. */
export function Skeleton({ className = "", style }: { className?: string; style?: CSSProperties }) {
  return <span aria-hidden className={`skeleton block ${className}`} style={style} />;
}

/** نقاط «يكتب الآن…» المتحركة. */
export function TypingDots() {
  return (
    <span className="inline-flex items-center gap-0.5" aria-label="يكتب الآن">
      {[0, 1, 2].map((i) => (
        <span key={i} className="typing-dot size-1.5 rounded-full bg-current" style={{ animationDelay: `${i * 150}ms` }} />
      ))}
    </span>
  );
}

/** تأخير متدرج لظهور العناصر المتتالية: <div className="stagger" style={stagger(i)} /> */
export const stagger = (index: number) => ({ "--i": index }) as CSSProperties;
