/**
 * رموز الصلاحيات، مطابقة لملف Permissions.cs في الخادم.
 * تُستخدم لإظهار القوائم والأزرار المسموحة فقط؛ الخادم هو من يفرض الصلاحية فعلياً.
 * (لاحقاً تُولَّد آلياً من نقطة /api/v1/identity/permissions بدل كتابتها يدوياً.)
 */
export const Permissions = {
  organization: { read: "org.structure.read", manage: "org.structure.manage", teamsAssign: "org.teams.assign" },
  identity: {
    usersRead: "identity.users.read",
    usersManage: "identity.users.manage",
    permissionsGrant: "identity.permissions.grant",
  },
  governance: {
    approvalsDecide: "governance.approvals.decide",
    auditRead: "governance.audit.read",
    policiesTechnical: "governance.policies.technical",
    policiesBusiness: "governance.policies.business",
  },
  field: {
    execute: "field.trips.execute",
    trackingRead: "field.tracking.read",
    expensesCreate: "field.expenses.create",
    closingApprove: "field.closing.approve",
    custodyRequest: "field.custody.request",
    custodyManage: "field.custody.manage",
  },
  sales: {
    invoiceCreate: "sales.invoices.create",
    read: "sales.documents.read",
    collectionCreate: "sales.collections.create",
    returnCreate: "sales.returns.create",
    receivablesRead: "sales.receivables.read",
    creditNoteIssue: "sales.creditnotes.issue",
  },
  profitability: {
    read: "profitability.reports.read",
    costParametersManage: "profitability.costparams.manage",
    alertsReceive: "profitability.alerts.receive",
    recommendationsDecide: "profitability.recommendations.decide",
  },
  catalog: {
    read: "catalog.products.read",
    pricesManage: "catalog.prices.manage",
    /** التكلفة والهامش وقيمة المخزون (F3.13): الخادم يحذف حقولها لمن لا يملكها، والواجهة تخفي أعمدتها. */
    costRead: "catalog.cost.read",
  },
  inventory: {
    read: "inventory.stock.read",
    requestCreate: "inventory.requests.create",
    loadingExecute: "inventory.loading.execute",
    transferExecute: "inventory.transfers.execute",
    receiptConfirm: "inventory.receipts.confirm",
    countPerform: "inventory.counts.perform",
    adjustmentApprove: "inventory.adjustments.approve",
    /** اعتماد تسوية فرق الاستلام (D5.8): مدير المبيعات والمدير العام بالدور، والمشرف بمنح فردي؛ ولا يعتمد طرف في الواقعة. */
    varianceApprove: "inventory.variance.approve",
  },
  planning: {
    read: "planning.plans.read",
    manage: "planning.plans.manage",
    approve: "planning.plans.approve",
    targetsManage: "planning.targets.manage",
  },
  customers: {
    read: "customers.customers.read",
    manage: "customers.customers.manage",
    assign: "customers.assignments.manage",
    prospectSubmit: "customers.prospects.submit",
    prospectReview: "customers.prospects.review",
    partnersManage: "customers.partners.manage",
  },
  notifications: {
    messages: "notify.messages.use",
    broadcast: "notify.broadcasts.send",
    notesWrite: "notify.notes.write",
    notesRead: "notify.notes.read",
  },
  integration: { manage: "integration.connectors.manage", clientsManage: "integration.clients.manage" },
  distribution: {
    read: "distribution.operations.read",
    manage: "distribution.operations.manage",
  },
  archive: {
    read: "archive.records.read",
    manage: "archive.records.manage",
    review: "archive.requests.review",
    override: "archive.records.override",
  },
} as const;
