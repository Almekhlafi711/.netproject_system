import { lazy, Suspense, type ComponentProps } from "react";
import { Skeleton } from "../ui/motion";

// مكتبة الخرائط تُحمَّل في ملف مستقل عند أول عرض لخريطة فقط
const GeoMap = lazy(() => import("./geo-map"));

export type { MapPath, MapPoint } from "./geo-map";

export function LazyMap(props: ComponentProps<typeof GeoMap>) {
  return (
    <Suspense fallback={<Skeleton className="w-full !rounded-xl" style={{ height: props.height ?? 420 }} />}>
      <GeoMap {...props} />
    </Suspense>
  );
}
