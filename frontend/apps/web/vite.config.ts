import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";
import tailwindcss from "@tailwindcss/vite";

// خادم التطوير يمرر طلبات /api إلى خادم .NET، فيرى المتصفح الواجهة والـ API من نفس الأصل (Origin):
// تعمل Cookie التجديد (SameSite=Strict) بلا مشاكل CORS. في الإنتاج يؤدي الخادم العكسي (Reverse proxy) الدور نفسه.
export default defineConfig({
  plugins: [react(), tailwindcss()],
  build: {
    rollupOptions: {
      output: {
        // فصل المكتبات في ملفات مستقلة: تُخزَّن في المتصفح طويلاً ولا يُعاد تنزيلها مع كل تحديث للكود
        manualChunks(id) {
          if (!id.includes("node_modules")) return undefined;
          if (id.includes("@microsoft/signalr")) return "signalr";
          if (id.includes("leaflet")) return "leaflet"; // يُحمَّل مع أول خريطة فقط
          if (id.includes("@tanstack")) return "tanstack";
          if (id.includes("lucide-react")) return "icons";
          if (/zod|react-hook-form|@hookform/.test(id)) return "forms";
          if (/[\\/]node_modules[\\/](react|react-dom|scheduler)[\\/]/.test(id)) return "react";
          return "vendor";
        },
      },
    },
  },
  server: {
    port: 5173,
    proxy: {
      "/api": {
        target: process.env.SMARTREP_API_URL ?? "https://localhost:7101",
        changeOrigin: false,
        secure: false, // شهادة التطوير المحلية موقعة ذاتياً
      },
      // الاتصال اللحظي (SignalR) يحتاج تمرير WebSocket
      "/hubs": {
        target: process.env.SMARTREP_API_URL ?? "https://localhost:7101",
        changeOrigin: false,
        secure: false,
        ws: true,
      },
    },
  },
});
