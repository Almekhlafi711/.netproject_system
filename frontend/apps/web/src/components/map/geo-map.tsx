import { useEffect, useRef } from "react";
import L from "leaflet";
import "leaflet/dist/leaflet.css";

/**
 * خريطة خفيفة (Leaflet + بيانات OpenStreetMap) تُحمَّل عند الحاجة فقط (lazy).
 * - نقاط ملونة، أو دبابيس مرقمة (خط السير)، أو صور رمزية بحلقة حالة (خريطة الفريق اللحظية).
 * - مسارات (polylines) لعرض ما قطعه المندوب، ونطاق جغرافي حول العميل (BR-11).
 * - وضع «اختيار الموقع» بنقرة، وتركيز على نقطة محددة.
 * - التأطير التلقائي مرة واحدة أو مع كل تحديث؛ الخريطة اللحظية تؤطر مرة واحدة كي لا تقفز مع كل حركة.
 */
export interface MapPoint {
  id: string;
  lat: number;
  lng: number;
  color: string;
  title: string;
  subtitle?: string;
  /** نصف قطر دائرة النطاق بالمتر (يُرسم حول النقطة). */
  radius?: number;
  muted?: boolean;
  /** رقم يظهر داخل الدبوس (ترتيب الزيارة في خط السير). */
  label?: string;
  /** أحرف أولى لصورة رمزية بحلقة بلون الحالة (المندوب على خريطة الفريق). */
  avatar?: string;
  /** نبضة حول الصورة الرمزية (المندوب يتحرك أو في زيارة الآن). */
  pulse?: boolean;
}

export interface MapPath {
  id: string;
  color: string;
  points: [number, number][];
  dashed?: boolean;
  weight?: number;
}

const SANAA: L.LatLngTuple = [15.3694, 44.191];

export default function GeoMap({
  points, onSelect, onPick, height = 420, zoom, selectedId, route, paths, fit = "always", focus,
}: {
  points: MapPoint[];
  onSelect?: (id: string) => void;
  onPick?: (lat: number, lng: number) => void;
  height?: number | string;
  zoom?: number;
  selectedId?: string | null;
  /** يرسم خطاً يصل النقاط بترتيبها (خط سير اليوم). */
  route?: boolean;
  paths?: MapPath[];
  fit?: "always" | "once" | "never";
  focus?: { lat: number; lng: number; zoom?: number } | null;
}) {
  const container = useRef<HTMLDivElement>(null);
  const map = useRef<L.Map | null>(null);
  const layer = useRef<L.LayerGroup | null>(null);
  const fitted = useRef(false);
  const handlers = useRef({ onSelect, onPick });
  handlers.current = { onSelect, onPick };

  // إنشاء الخريطة مرة واحدة
  useEffect(() => {
    if (!container.current) return;
    const instance = L.map(container.current, { zoomControl: true, attributionControl: true }).setView(SANAA, zoom ?? 12);
    L.tileLayer("https://tile.openstreetmap.org/{z}/{x}/{y}.png", {
      maxZoom: 19,
      attribution: '&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap</a>',
    }).addTo(instance);
    layer.current = L.layerGroup().addTo(instance);
    instance.on("click", (e: L.LeafletMouseEvent) => handlers.current.onPick?.(e.latlng.lat, e.latlng.lng));
    map.current = instance;
    fitted.current = false;

    // الخريطة داخل تبويب قد يكون مخفياً عند إنشائها: نعيد حساب الحجم عند ظهورها
    const observer = new ResizeObserver(() => instance.invalidateSize());
    observer.observe(container.current);
    return () => {
      observer.disconnect();
      instance.remove();
      map.current = null;
    };
  }, [zoom]);

  // رسم الطبقات عند تغيرها
  useEffect(() => {
    const instance = map.current;
    const group = layer.current;
    if (!instance || !group) return;
    group.clearLayers();

    for (const path of paths ?? []) {
      if (path.points.length > 1) {
        L.polyline(path.points, { color: path.color, weight: path.weight ?? 4, opacity: 0.75, dashArray: path.dashed ? "6 8" : undefined, lineCap: "round" }).addTo(group);
      }
    }

    if (route && points.length > 1) {
      L.polyline(points.map((p) => [p.lat, p.lng] as L.LatLngTuple), { color: "#12365c", weight: 3, opacity: 0.7, dashArray: "8 6" }).addTo(group);
    }

    for (const p of points) {
      const selected = p.id === selectedId;
      if (p.radius) {
        L.circle([p.lat, p.lng], { radius: p.radius, color: p.color, weight: 1, fillOpacity: 0.08, dashArray: "4 4" }).addTo(group);
      }

      let marker: L.Marker | L.CircleMarker;
      if (p.avatar) {
        marker = L.marker([p.lat, p.lng], {
          zIndexOffset: selected ? 1000 : 500,
          icon: L.divIcon({
            className: "",
            html: `<span class="map-avatar${selected ? " is-selected" : ""}${p.pulse ? " is-live" : ""}" style="--ring:${p.color}">${escapeHtml(p.avatar)}</span>`,
            iconSize: [40, 40],
            iconAnchor: [20, 20],
          }),
        });
      } else if (p.label) {
        marker = L.marker([p.lat, p.lng], {
          icon: L.divIcon({
            className: "",
            html: `<span class="map-pin${selected ? " is-selected" : ""}" style="background:${p.color};${p.muted ? "opacity:.55" : ""}">${escapeHtml(p.label)}</span>`,
            iconSize: [28, 28],
            iconAnchor: [14, 14],
          }),
        });
      } else {
        marker = L.circleMarker([p.lat, p.lng], {
          radius: selected ? 11 : 8,
          color: "#ffffff",
          weight: selected ? 3 : 2,
          fillColor: p.color,
          fillOpacity: p.muted ? 0.45 : 0.95,
        });
      }

      marker.addTo(group);
      marker.bindTooltip(`<b>${escapeHtml(p.title)}</b>${p.subtitle ? `<br/><span style="opacity:.75">${escapeHtml(p.subtitle)}</span>` : ""}`, {
        direction: "top", offset: [0, p.avatar ? -18 : -6],
      });
      marker.on("click", (e) => {
        L.DomEvent.stopPropagation(e);
        handlers.current.onSelect?.(p.id);
      });
    }

    const shouldFit = fit === "always" || (fit === "once" && !fitted.current);
    const all = [...points.map((p) => [p.lat, p.lng] as L.LatLngTuple), ...(paths ?? []).flatMap((p) => p.points)];
    if (shouldFit && all.length) {
      if (all.length === 1) instance.setView(all[0]!, zoom ?? 15);
      else instance.fitBounds(L.latLngBounds(all), { padding: [40, 40], maxZoom: 16 });
      fitted.current = true;
    }
  }, [points, paths, selectedId, zoom, route, fit]);

  // تركيز على نقطة (مندوب مختار في القائمة)
  useEffect(() => {
    if (focus && map.current) map.current.flyTo([focus.lat, focus.lng], focus.zoom ?? 15, { duration: 0.8 });
  }, [focus]);

  return (
    <div
      ref={container}
      style={{ height }}
      className={`geo-map relative z-0 overflow-hidden rounded-xl ring-1 ring-line ${onPick ? "cursor-crosshair" : ""}`}
      role="application"
      aria-label="خريطة"
    />
  );
}

function escapeHtml(text: string) {
  return text.replace(/[&<>"']/g, (c) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" })[c]!);
}
