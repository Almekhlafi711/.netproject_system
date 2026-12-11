import { lazy, type ComponentType } from "react";
import { HomePage } from "../pages/home-page";

type ScreenProps = { params?: Record<string, string> };
type Screen = ComponentType<ScreenProps>;

/**
 * تحميل كسول لكل ملف شاشات (Code splitting): لا يُنزَّل كود الشاشة إلا عند فتح تبويبها أول مرة،
 * فيبقى التحميل الأول للتطبيق خفيفاً مهما كثرت الوحدات، ويُخزَّن كل جزء في ذاكرة المتصفح مستقلاً.
 * عدة شاشات من ملف واحد تشترك في جزء واحد (الاستيراد يُنفَّذ مرة).
 */
function from<M>(load: () => Promise<M>) {
  return (name: keyof M): Screen => lazy(() => load().then((m) => ({ default: m[name] as Screen })));
}

const territories = from(() => import("../features/org/territories-screen"));
const teams = from(() => import("../features/org/teams-screen"));
const branches = from(() => import("../features/org/branches-screen"));
const audit = from(() => import("../features/admin/audit-screen"));
const policies = from(() => import("../features/admin/policies-screen"));
const reports = from(() => import("../features/reports/reports-screen"));
const settings = from(() => import("../features/settings/settings-screen"));
const erp = from(() => import("../features/integration/erp-screen"));
const apiClients = from(() => import("../features/integration/api-clients-screen"));
const messages = from(() => import("../features/messages/messages-screen"));
const broadcasts = from(() => import("../features/messages/broadcasts-screen"));
const archive = from(() => import("../features/archive/archive-screen"));
const customers = from(() => import("../features/customers/customers-screen"));
const customer360 = from(() => import("../features/customers/customer-360"));
const prospects = from(() => import("../features/customers/prospects-screen"));
const assignments = from(() => import("../features/customers/assignments-screen"));
const partners = from(() => import("../features/customers/partners-screen"));
const products = from(() => import("../features/catalog/products-screen"));
const priceLists = from(() => import("../features/catalog/price-lists-screen"));
const discounts = from(() => import("../features/catalog/discounts-screen"));
const plans = from(() => import("../features/planning/plans-screen"));
const planEditor = from(() => import("../features/planning/plan-editor"));
const dayRoute = from(() => import("../features/planning/day-route-screen"));
const targets = from(() => import("../features/planning/targets-screen"));
const liveMap = from(() => import("../features/field/live-map-screen"));
const tripDetail = from(() => import("../features/field/trip-detail"));
const field = from(() => import("../features/field/field-screens"));
const myField = from(() => import("../features/field/my-field-screen"));
const stock = from(() => import("../features/inventory/stock-screens"));
const stockDocs = from(() => import("../features/inventory/document-screens"));
const variances = from(() => import("../features/inventory/variances-screen"));
const myVan = from(() => import("../features/inventory/my-van-screen"));
const pos = from(() => import("../features/sales/pos-screen"));
const salesDashboard = from(() => import("../features/sales/sales-dashboard"));
const sales = from(() => import("../features/sales/sales-screens"));
const creditNotes = from(() => import("../features/sales/credit-notes-screen"));
const salesDocs = from(() => import("../features/sales/documents"));
const fieldFinance = from(() => import("../features/field/finance-screens"));
const approvals = from(() => import("../features/governance/approvals-screen"));
const users = from(() => import("../features/admin/users-screen"));
const roles = from(() => import("../features/admin/roles-screen"));
const grants = from(() => import("../features/admin/permission-grants"));
const signIns = from(() => import("../features/admin/sign-in-events-screen"));
const staffing = from(() => import("../features/org/staffing-screen"));
const profitDashboard = from(() => import("../features/profitability/profit-dashboard"));
const profit = from(() => import("../features/profitability/profit-screens"));
const profitCenters = from(() => import("../features/profitability/profit-centers"));
const integrity = from(() => import("../features/profitability/target-integrity"));
const forecast = from(() => import("../features/profitability/forecast-screen"));
const distribution = from(() => import("../features/distribution/distribution-screens"));
const notes = from(() => import("../features/notes/notes-screens"));
const team = from(() => import("../features/team/team-screens"));

/**
 * سجل الشاشات: مفتاح الشاشة (كما في navigation.ts) ← مكوّنها.
 * إضافة شاشة جديدة = مكوّن + سطر هنا + عقدة في navigation.ts.
 */
export const screens: Record<string, Screen> = {
  home: HomePage,
  "org.branches": branches("BranchesScreen"),
  "org.territories": territories("TerritoriesScreen"),
  "org.teams": teams("TeamsScreen"),
  "org.staffing": staffing("StaffingScreen"),
  "profit.dashboard": profitDashboard("ProfitDashboardScreen"),
  "profit.analysis": profit("ProfitAnalysisScreen"),
  "profit.operations": profit("ProfitOperationsScreen"),
  "profit.operation": profit("ProfitOperationScreen"),
  "profit.alerts": profit("ProfitAlertsScreen"),
  "profit.parameters": profit("CostParametersScreen"),
  "profit.centers": profitCenters("ProfitCentersScreen"),
  "profit.integrity": integrity("TargetIntegrityScreen"),
  "profit.forecast": forecast("ForecastScreen"),
  "dist.dashboard": distribution("DistributionDashboardScreen"),
  "dist.orders": distribution("PartnerOrdersScreen"),
  "dist.order": distribution("PartnerOrderScreen"),
  "dist.documents": distribution("ChannelDocumentsScreen"),
  "dist.account": distribution("PartnerAccountScreen"),
  "team.performance": team("TeamPerformanceScreen"),
  "team.rep": team("Rep360Screen"),
  "team.notes": notes("PerformanceNotesScreen"),
  "my.notes": notes("MyNotesScreen"),
  "crm.customers": customers("CustomersScreen"),
  "crm.customer": customer360("Customer360Screen"),
  "crm.prospects": prospects("ProspectsScreen"),
  "crm.assignments": assignments("AssignmentsScreen"),
  "crm.partners": partners("PartnersScreen"),
  "planning.plans": plans("PlansScreen"),
  "planning.plan": planEditor("PlanEditorScreen"),
  "planning.day": dayRoute("DayRouteScreen"),
  "planning.targets": targets("TargetsScreen"),
  "field.my": myField("MyFieldScreen"),
  "field.live": liveMap("LiveMapScreen"),
  "field.trips": field("TripsScreen"),
  "field.trip": tripDetail("TripDetailScreen"),
  "field.visits": field("VisitsScreen"),
  "field.alerts": field("AlertsScreen"),
  "field.expenses": fieldFinance("ExpensesScreen"),
  "field.closing": fieldFinance("ClosingScreen"),
  "field.closings": fieldFinance("ClosingsScreen"),
  "field.custody": fieldFinance("CustodyScreen"),
  "gov.approvals": approvals("ApprovalsScreen"),
  "sales.pos": pos("PosScreen"),
  "sales.dashboard": salesDashboard("SalesDashboardScreen"),
  "sales.invoices": sales("InvoicesScreen"),
  "sales.invoice": salesDocs("InvoiceDocumentScreen"),
  "sales.collections": sales("CollectionsScreen"),
  "sales.receipt": salesDocs("ReceiptDocumentScreen"),
  "sales.receivables": sales("ReceivablesScreen"),
  "sales.statement": salesDocs("StatementScreen"),
  "sales.returns": sales("ReturnsScreen"),
  "sales.creditnotes": creditNotes("CreditNotesScreen"),
  "sales.approvals": sales("SalesApprovalsScreen"),
  "inventory.van": myVan("MyVanScreen"),
  "inventory.overview": stock("InventoryOverviewScreen"),
  "inventory.stock": stock("StockMatrixScreen"),
  "inventory.movements": stock("MovementsScreen"),
  "inventory.requests": stockDocs("RequestsScreen"),
  "inventory.transfers": stockDocs("TransfersScreen"),
  "inventory.variances": variances("VariancesScreen"),
  "inventory.counts": stockDocs("CountsScreen"),
  "catalog.products": products("ProductsScreen"),
  "catalog.pricelists": priceLists("PriceListsScreen"),
  "catalog.discounts": discounts("DiscountsScreen"),
  "comms.messages": messages("MessagesScreen"),
  "comms.broadcasts": broadcasts("BroadcastsScreen"),
  "archive.records": archive("ArchiveScreen"),
  "archive.requests": archive("ArchiveRequestsScreen"),
  "admin.users": users("UsersScreen"),
  "admin.roles": roles("RolesScreen"),
  "admin.grants": grants("PermissionGrantsScreen"),
  "admin.signins": signIns("SignInEventsScreen"),
  "admin.audit": audit("AuditScreen"),
  "admin.policies": policies("PoliciesScreen"),
  "admin.erp": erp("ErpScreen"),
  "admin.apiclients": apiClients("ApiClientsScreen"),
  "reports.center": reports("ReportsScreen"),
  settings: settings("SettingsScreen"),
};
