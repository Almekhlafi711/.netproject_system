// سيناريو عرض للمخزون (للتطوير والعرض فقط): يمرّ عبر الـ API نفسها فتُطبَّق كل قواعد العمل
// (BR-02، BR-09، منع الرصيد السالب). يُنشئ طلبات بانتظار التحميل، وتحميلاً «في الطريق»،
// واستلاماً مطابقاً، واستلاماً بنقص ينتظر الاعتماد، وجرداً أعمى بفرق ينتظر المشرف.
// الاستخدام (والـ API تعمل):  node scripts/demo-inventory.mjs <كلمة مرور المستخدمين التجريبيين>
// كل تشغيل يضيف مستندات جديدة، فشغّله مرة واحدة على قاعدة جديدة.

process.env.NODE_TLS_REJECT_UNAUTHORIZED = "0"; // شهادة التطوير المحلية فقط
const BASE = process.env.SR_API ?? "https://localhost:7101";
const PASSWORD = process.argv[2] ?? process.env.SR_PASS;
if (!PASSWORD) throw new Error("مرّر كلمة مرور المستخدمين التجريبيين");

async function login(userName) {
  const r = await fetch(`${BASE}/api/v1/auth/login`, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ userName, password: PASSWORD, deviceId: `demo-${userName}`, deviceName: "Demo script", platform: "web" }),
  });
  if (!r.ok) throw new Error(`login ${userName}: ${r.status}`);
  const { accessToken } = await r.json();
  const call = async (method, path, body) => {
    const res = await fetch(`${BASE}${path}`, {
      method,
      headers: { Authorization: `Bearer ${accessToken}`, "Content-Type": "application/json" },
      body: body === undefined ? undefined : JSON.stringify(body),
    });
    const text = await res.text();
    if (!res.ok) throw new Error(`${userName} ${method} ${path}: ${res.status} ${text}`);
    return text ? JSON.parse(text) : null;
  };
  return { get: (p) => call("GET", p), post: (p, b) => call("POST", p, b ?? {}) };
}

const keeper = await login("store1");
const [rep2, rep3, rep4] = await Promise.all(["rep2", "rep3", "rep4"].map(login));

const locations = await keeper.get("/api/v1/inventory/locations");
const warehouse = locations.find((l) => l.kind === "Warehouse");
const stock = (await keeper.get(`/api/v1/inventory/balances?locationId=${warehouse.id}`)).filter((b) => b.quantity > 40);
const pick = (from, n, q) => stock.slice(from, from + n).map((b, i) => ({ productId: b.productId, quantity: q + i * 2 }));

// 1) استلام مطابق: rep2 يطلب، الأمين يحمّل كاملاً، المندوب يؤكد
const r1 = await rep2.post("/api/v1/inventory/requests", { lines: pick(0, 3, 6), notes: "تعبئة أسبوعية" });
const t1 = await keeper.post(`/api/v1/inventory/requests/${r1}/load`, { lines: null });
const t1doc = (await rep2.get("/api/v1/inventory/transfers?status=InTransit")).find((t) => t.id === t1);
await rep2.post(`/api/v1/inventory/transfers/${t1}/receive`, { lines: t1doc.lines.map((l) => ({ productId: l.productId, quantity: l.quantity })) });
console.log("✓ استلام مطابق لـ rep2");

// 2) استلام بنقص: rep4 يستلم أقل بكرتونة في صنف واحد ← بانتظار اعتماد الفروق
const r2 = await rep4.post("/api/v1/inventory/requests", { lines: pick(3, 3, 8) });
const t2 = await keeper.post(`/api/v1/inventory/requests/${r2}/load`, { lines: null });
const t2doc = (await rep4.get("/api/v1/inventory/transfers?status=InTransit")).find((t) => t.id === t2);
await rep4.post(`/api/v1/inventory/transfers/${t2}/receive`, {
  lines: t2doc.lines.map((l, i) => ({ productId: l.productId, quantity: i === 0 ? l.quantity - 1 : l.quantity })),
  note: "كرتونة تالفة أثناء النقل",
});
console.log("✓ استلام بنقص لـ rep4 (بانتظار اعتماد المشرف)");

// 3) تحميل «في الطريق»: rep3 لم يؤكد الاستلام بعد
const r3 = await rep3.post("/api/v1/inventory/requests", { lines: pick(6, 4, 5), notes: "طلبية سوبرماركت حدة" });
await keeper.post(`/api/v1/inventory/requests/${r3}/load`, { lines: pick(6, 4, 5).map((l, i) => (i === 1 ? { ...l, quantity: l.quantity - 2 } : l)) });
console.log("✓ تحميل في الطريق إلى rep3");

// 4) طلبات بانتظار التحميل
await rep2.post("/api/v1/inventory/requests", { lines: pick(10, 2, 4), notes: "نفاد متوقع قبل الخميس" });
await rep4.post("/api/v1/inventory/requests", { lines: pick(12, 3, 3) });
console.log("✓ طلبان بانتظار التحميل");

// 5) جرد أعمى لسيارة rep2 بفرق نقص ووحدة زائدة ← بانتظار المشرف
const van2 = await rep2.get("/api/v1/inventory/my-van");
await rep2.post("/api/v1/inventory/counts", {
  lines: van2.stock.map((b, i) => ({ productId: b.productId, quantity: i === 0 ? b.quantity - 2 : i === 1 ? b.quantity + 1 : b.quantity })),
  notes: "جرد نهاية الأسبوع",
});
console.log("✓ جرد أعمى لـ rep2 بانتظار الاعتماد");
