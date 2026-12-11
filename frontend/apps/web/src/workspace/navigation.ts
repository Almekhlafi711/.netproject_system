import type { LucideIcon } from "lucide-react";
import {
  Activity, AlertOctagon, CloudUpload, KeyRound, FileMinus2, FileSpreadsheet, Calculator, ListTree, NotebookPen, ScanSearch, SlidersHorizontal, TrendingUp, Trophy, UserRoundCog,
  Archive, ArrowLeftRight, BadgePercent, BellRing, Building2, CalendarRange, CheckCheck, Crosshair, Footprints, MapPinned, Navigation, Route, FileClock, GitBranch, Handshake, LayoutDashboard, Map, Megaphone, MessagesSquare,
  Package, ScrollText, Boxes, Briefcase, ClipboardList, Inbox, ReceiptText as Receipt, Wallet, BarChart3, FileText, ReceiptText, Scale, ShieldAlert, ShoppingCart, Undo2, ClipboardCheck, Grid3x3, History, PackageOpen, Truck, Warehouse, Settings2, ShieldCheck, ShieldPlus, LogIn, Store, Tags, Target, UserCog, Users,
} from "lucide-react";
import { Permissions } from "@smartrep/shared";

/**
 * شجرة الأنظمة والشاشات (على طريقة أونكس): كل عقدة إما مجموعة (children) أو شاشة (screen).
 * - `permission`: لا تظهر الشاشة (ولا المجموعة إن خلت من شاشات مسموحة) إلا لمن يملك الصلاحية.
 * - `color`: لون القسم (فكرة النموذج الأولي) يميّز كل نظام بصرياً في القائمة وشريط الوحدات.
 * إضافة شاشة جديدة = عقدة هنا + تسجيلها في screens.tsx.
 */
export interface NavNode {
  id: string;
  title: string;
  icon?: LucideIcon;
  color?: string;
  permission?: string;
  screen?: string;
  children?: NavNode[];
}

export const navigation: NavNode[] = [
  { id: "home", title: "الرئيسية", icon: LayoutDashboard, color: "var(--sr-section-home)", screen: "home" },
  {
    id: "org",
    title: "الهيكل التنظيمي",
    icon: Building2,
    color: "var(--sr-section-org)",
    children: [
      { id: "org.branches", title: "الفروع", icon: GitBranch, permission: Permissions.organization.read, screen: "org.branches" },
      { id: "org.territories", title: "المناطق البيعية", icon: Map, permission: Permissions.organization.read, screen: "org.territories" },
      { id: "org.teams", title: "فرق المبيعات", icon: Users, permission: Permissions.organization.read, screen: "org.teams" },
      { id: "org.staffing", title: "توزيع الفرق والمشرفين", icon: UserRoundCog, permission: Permissions.organization.teamsAssign, screen: "org.staffing" },
    ],
  },
  {
    id: "crm",
    title: "العملاء",
    icon: Store,
    color: "var(--sr-section-crm)",
    children: [
      { id: "crm.customers", title: "قائمة العملاء", icon: Store, permission: Permissions.customers.read, screen: "crm.customers" },
      { id: "crm.prospects", title: "العملاء المستهدفون", icon: Target, permission: Permissions.customers.read, screen: "crm.prospects" },
      { id: "crm.assignments", title: "الإسناد والتحويل", icon: ArrowLeftRight, permission: Permissions.customers.read, screen: "crm.assignments" },
      { id: "crm.partners", title: "الموزعون والوكلاء", icon: Handshake, permission: Permissions.customers.read, screen: "crm.partners" },
    ],
  },
  {
    id: "planning",
    title: "التخطيط",
    icon: CalendarRange,
    color: "var(--sr-section-planning)",
    children: [
      { id: "planning.plans", title: "خطط السير", icon: CalendarRange, permission: Permissions.planning.read, screen: "planning.plans" },
      { id: "planning.day", title: "مسار اليوم", icon: Route, permission: Permissions.planning.read, screen: "planning.day" },
      { id: "planning.targets", title: "الأهداف", icon: Crosshair, permission: Permissions.planning.read, screen: "planning.targets" },
    ],
  },
  {
    id: "field",
    title: "التتبع الميداني",
    icon: MapPinned,
    color: "var(--sr-section-field)",
    children: [
      { id: "field.my", title: "رحلتي اليوم", icon: Navigation, permission: Permissions.field.execute, screen: "field.my" },
      { id: "field.live", title: "الخريطة اللحظية", icon: MapPinned, permission: Permissions.field.trackingRead, screen: "field.live" },
      { id: "field.trips", title: "الرحلات", icon: Footprints, permission: Permissions.field.trackingRead, screen: "field.trips" },
      { id: "field.visits", title: "الزيارات", icon: CheckCheck, permission: Permissions.field.trackingRead, screen: "field.visits" },
      { id: "field.alerts", title: "التنبيهات الميدانية", icon: BellRing, permission: Permissions.field.trackingRead, screen: "field.alerts" },
      { id: "field.expenses", title: "المصروفات", icon: Receipt, permission: `${Permissions.field.expensesCreate}|${Permissions.field.trackingRead}|${Permissions.governance.approvalsDecide}`, screen: "field.expenses" },
      { id: "field.closing", title: "الإغلاق اليومي", icon: Wallet, permission: Permissions.field.execute, screen: "field.closing" },
      { id: "field.closings", title: "الإغلاقات اليومية", icon: ClipboardList, permission: `${Permissions.field.trackingRead}|${Permissions.governance.approvalsDecide}`, screen: "field.closings" },
      { id: "field.custody", title: "العهد والأصول", icon: Briefcase, permission: `${Permissions.field.custodyRequest}|${Permissions.field.custodyManage}|${Permissions.governance.approvalsDecide}`, screen: "field.custody" },
    ],
  },
  {
    id: "sales",
    title: "المبيعات والتحصيل",
    icon: ShoppingCart,
    color: "var(--sr-section-sales)",
    children: [
      { id: "sales.pos", title: "نقطة البيع", icon: ShoppingCart, permission: Permissions.sales.invoiceCreate, screen: "sales.pos" },
      { id: "sales.dashboard", title: "لوحة المبيعات", icon: BarChart3, permission: Permissions.sales.read, screen: "sales.dashboard" },
      { id: "sales.invoices", title: "الفواتير", icon: FileText, permission: Permissions.sales.read, screen: "sales.invoices" },
      { id: "sales.collections", title: "التحصيل", icon: ReceiptText, permission: Permissions.sales.read, screen: "sales.collections" },
      { id: "sales.receivables", title: "الذمم وأعمار الديون", icon: Scale, permission: Permissions.sales.receivablesRead, screen: "sales.receivables" },
      { id: "sales.returns", title: "المرتجعات", icon: Undo2, permission: Permissions.sales.read, screen: "sales.returns" },
      { id: "sales.creditnotes", title: "الإشعارات الدائنة", icon: FileMinus2, permission: Permissions.sales.read, screen: "sales.creditnotes" },
      { id: "sales.approvals", title: "اعتمادات المبيعات", icon: ShieldAlert, permission: Permissions.governance.approvalsDecide, screen: "sales.approvals" },
    ],
  },
  {
    id: "profit",
    title: "الربحية",
    icon: TrendingUp,
    color: "var(--sr-section-profit)",
    // الربحية كلها مبنية على التكلفة: الخادم يغلق نقاطها دون catalog.cost.read (F3.13)، فلا تظهر المجموعة دونها
    permission: Permissions.catalog.costRead,
    children: [
      { id: "profit.dashboard", title: "لوحة الربحية", icon: TrendingUp, permission: Permissions.profitability.read, screen: "profit.dashboard" },
      { id: "profit.centers", title: "مراكز الربحية", icon: Trophy, permission: Permissions.profitability.read, screen: "profit.centers" },
      { id: "profit.analysis", title: "تحليل الربحية", icon: ListTree, permission: Permissions.profitability.read, screen: "profit.analysis" },
      { id: "profit.integrity", title: "كشف الأهداف والهوامش", icon: ScanSearch, permission: Permissions.profitability.read, screen: "profit.integrity" },
      { id: "profit.forecast", title: "التنبؤ والتوصيات", icon: Activity, permission: Permissions.profitability.read, screen: "profit.forecast" },
      { id: "profit.operations", title: "ربحية العمليات", icon: Calculator, permission: Permissions.profitability.read, screen: "profit.operations" },
      { id: "profit.alerts", title: "إنذارات الخسارة", icon: AlertOctagon, permission: Permissions.profitability.alertsReceive, screen: "profit.alerts" },
      { id: "profit.parameters", title: "معاملات التكلفة", icon: SlidersHorizontal, permission: Permissions.profitability.read, screen: "profit.parameters" },
    ],
  },
  {
    id: "reports",
    title: "التقارير",
    icon: FileSpreadsheet,
    color: "var(--sr-section-reports)",
    children: [
      {
        id: "reports.center", title: "مركز التقارير", icon: FileSpreadsheet,
        permission: [
          Permissions.profitability.read, Permissions.sales.read, Permissions.sales.receivablesRead, Permissions.field.trackingRead,
          Permissions.field.expensesCreate, Permissions.governance.approvalsDecide, Permissions.inventory.read, Permissions.distribution.read,
        ].join("|"),
        screen: "reports.center",
      },
    ],
  },
  {
    id: "dist",
    title: "الموزعون والوكلاء",
    icon: Handshake,
    color: "var(--sr-section-dist)",
    children: [
      { id: "dist.dashboard", title: "لوحة القناة", icon: Handshake, permission: Permissions.distribution.read, screen: "dist.dashboard" },
      { id: "dist.orders", title: "طلبيات الشركاء", icon: ClipboardList, permission: Permissions.distribution.read, screen: "dist.orders" },
      { id: "dist.documents", title: "التحصيل والشحن والحملات", icon: ReceiptText, permission: Permissions.distribution.read, screen: "dist.documents" },
    ],
  },
  {
    id: "team",
    title: "فريق المبيعات",
    icon: Users,
    color: "var(--sr-section-team)",
    children: [
      { id: "team.performance", title: "أداء الفريق", icon: Users, permission: `${Permissions.profitability.read}|${Permissions.notifications.notesRead}`, screen: "team.performance" },
      { id: "team.notes", title: "ملاحظات الأداء", icon: NotebookPen, permission: Permissions.notifications.notesRead, screen: "team.notes" },
      { id: "my.notes", title: "ملاحظاتي", icon: NotebookPen, permission: Permissions.field.execute, screen: "my.notes" },
    ],
  },
  {
    id: "inventory",
    title: "المخزون",
    icon: Warehouse,
    color: "var(--sr-section-inventory)",
    children: [
      { id: "inventory.van", title: "سيارتي", icon: Truck, permission: Permissions.inventory.requestCreate, screen: "inventory.van" },
      { id: "inventory.overview", title: "لوحة المخزون", icon: Boxes, permission: Permissions.inventory.read, screen: "inventory.overview" },
      { id: "inventory.stock", title: "الأرصدة حسب الموقع", icon: Grid3x3, permission: Permissions.inventory.read, screen: "inventory.stock" },
      { id: "inventory.movements", title: "دفتر الحركات", icon: History, permission: Permissions.inventory.read, screen: "inventory.movements" },
      { id: "inventory.requests", title: "طلبات المخزون", icon: PackageOpen, permission: Permissions.inventory.read, screen: "inventory.requests" },
      { id: "inventory.transfers", title: "التحويلات والاستلام", icon: Truck, permission: Permissions.inventory.read, screen: "inventory.transfers" },
      { id: "inventory.variances", title: "فروق الاستلام", icon: Scale, permission: Permissions.inventory.read, screen: "inventory.variances" },
      { id: "inventory.counts", title: "الجرد والتسويات", icon: ClipboardCheck, permission: Permissions.inventory.read, screen: "inventory.counts" },
    ],
  },
  {
    id: "catalog",
    title: "المنتجات والأسعار",
    icon: Package,
    color: "var(--sr-section-catalog)",
    children: [
      { id: "catalog.products", title: "الأصناف", icon: Package, permission: Permissions.catalog.read, screen: "catalog.products" },
      { id: "catalog.pricelists", title: "قوائم الأسعار", icon: Tags, permission: Permissions.catalog.read, screen: "catalog.pricelists" },
      { id: "catalog.discounts", title: "قواعد الخصم", icon: BadgePercent, permission: Permissions.catalog.read, screen: "catalog.discounts" },
    ],
  },
  {
    id: "comms",
    title: "المراسلات",
    icon: MessagesSquare,
    color: "var(--sr-section-comms)",
    children: [
      { id: "comms.messages", title: "المحادثات", icon: MessagesSquare, permission: Permissions.notifications.messages, screen: "comms.messages" },
      { id: "comms.broadcasts", title: "الإعلانات", icon: Megaphone, permission: Permissions.notifications.messages, screen: "comms.broadcasts" },
    ],
  },
  {
    id: "archive",
    title: "الأرشيف",
    icon: Archive,
    color: "var(--sr-section-archive)",
    children: [
      { id: "archive.records", title: "الأرشيف المركزي", icon: Archive, permission: Permissions.archive.read, screen: "archive.records" },
      { id: "archive.requests", title: "طلبات التعديل", icon: FileClock, permission: Permissions.archive.read, screen: "archive.requests" },
    ],
  },
  {
    id: "gov",
    title: "الاعتمادات والحوكمة",
    icon: ShieldCheck,
    color: "var(--sr-section-gov)",
    children: [
      {
        id: "gov.approvals", title: "مركز الاعتمادات", icon: Inbox,
        permission: `${Permissions.governance.approvalsDecide}|${Permissions.field.execute}|${Permissions.field.custodyRequest}|${Permissions.field.custodyManage}`,
        screen: "gov.approvals",
      },
    ],
  },
  {
    id: "admin",
    title: "إدارة النظام",
    icon: ShieldCheck,
    color: "var(--sr-section-admin)",
    children: [
      { id: "admin.users", title: "المستخدمون", icon: UserCog, permission: Permissions.identity.usersRead, screen: "admin.users" },
      { id: "admin.roles", title: "الأدوار والصلاحيات", icon: ShieldCheck, permission: Permissions.identity.usersRead, screen: "admin.roles" },
      { id: "admin.grants", title: "الصلاحيات الإضافية", icon: ShieldPlus, permission: Permissions.identity.usersRead, screen: "admin.grants" },
      { id: "admin.signins", title: "سجل الدخول", icon: LogIn, permission: Permissions.identity.usersRead, screen: "admin.signins" },
      { id: "admin.audit", title: "سجل التدقيق", icon: ScrollText, permission: Permissions.governance.auditRead, screen: "admin.audit" },
      { id: "admin.policies", title: "السياسات", icon: Settings2, permission: `${Permissions.governance.policiesTechnical}|${Permissions.governance.policiesBusiness}`, screen: "admin.policies" },
      { id: "admin.erp", title: "التكامل مع ERP", icon: CloudUpload, permission: Permissions.integration.manage, screen: "admin.erp" },
      { id: "admin.apiclients", title: "عملاء الـ API", icon: KeyRound, permission: Permissions.integration.clientsManage, screen: "admin.apiclients" },
    ],
  },
  { id: "settings", title: "الإعدادات", icon: UserCog, color: "var(--sr-section-admin)", screen: "settings" },
];

/** يُبقي فقط العقد المسموحة للمستخدم، ويحذف المجموعات الفارغة. */
export function filterNavigation(nodes: NavNode[], has: (permission: string) => boolean): NavNode[] {
  return nodes.flatMap((node) => {
    // «أ|ب» = يكفي امتلاك أيٍّ منها (شاشة يراها المندوب لنفسه والمشرف لفريقه)
    if (node.permission && !node.permission.split("|").some(has)) return [];
    if (!node.children) return [node];
    const children = filterNavigation(node.children, has);
    return children.length ? [{ ...node, children }] : [];
  });
}

/** كل الشاشات بشكل مسطح (للوحة الأوامر والبحث)، مع لون مجموعتها. */
export function flattenScreens(nodes: NavNode[], color?: string): NavNode[] {
  return nodes.flatMap((n) =>
    n.children ? flattenScreens(n.children, n.color) : n.screen ? [{ ...n, color: n.color ?? color }] : [],
  );
}

/** المجموعة التي تتبعها شاشة معينة (لتمييز القسم النشط في شريط الوحدات). */
export function groupOf(screen: string): string | undefined {
  return navigation.find((n) => n.screen === screen || n.children?.some((c) => c.screen === screen))?.id
    ?? navigation.find((n) => n.id === screen.split(".")[0])?.id;
}
