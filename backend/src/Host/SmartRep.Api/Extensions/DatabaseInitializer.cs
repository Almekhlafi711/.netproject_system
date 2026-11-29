using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Catalog.Infrastructure;
using SmartRep.Catalog.Infrastructure.Persistence;
using SmartRep.Customers.Infrastructure;
using SmartRep.Customers.Infrastructure.Persistence;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Customers.Domain.Customers;
using SmartRep.Planning.Infrastructure;
using SmartRep.Planning.Infrastructure.Persistence;
using SmartRep.Governance.Infrastructure;
using SmartRep.Governance.Infrastructure.Persistence;
using SmartRep.Identity.Infrastructure;
using SmartRep.Identity.Infrastructure.Persistence;
using SmartRep.Infrastructure.Common.Modules;
using SmartRep.Infrastructure.Common.Persistence;
using SmartRep.Infrastructure.Common.Persistence.Documentation;
using SmartRep.Notifications.Infrastructure.Persistence;
using SmartRep.Organization.Infrastructure;
using SmartRep.Organization.Infrastructure.Persistence;

namespace SmartRep.Api.Extensions;

/// <summary>إعدادات الزرع الأولي (قسم "Seed"). كلمات المرور تأتي من user-secrets أو متغيرات البيئة فقط.</summary>
internal sealed class SeedOptions
{
    public bool MigrateOnStartup { get; init; }

    public string CompanyCode { get; init; } = "DEMO";

    public string CompanyName { get; init; } = "شركة التوزيع";

    public string AdminUserName { get; init; } = "admin";

    public string? AdminPassword { get; init; }

    /// <summary>إنشاء مستخدم تجريبي لكل دور (بيئة التطوير فقط).</summary>
    public bool DemoUsers { get; init; }

    public string? DemoPassword { get; init; }
}

/// <summary>
/// تهيئة قاعدة البيانات عند التشغيل: تطبيق الـ Migrations لكل وحدة بالترتيب، ثم الزرع الأولي.
/// في الإنتاج يُفضَّل تعطيل MigrateOnStartup وتطبيق سكربت SQL مُراجَع بمستخدم له صلاحيات تعديل البنية،
/// لأن مستخدم التطبيق نفسه يجب ألا يملك صلاحية تغيير الجداول (مبدأ أقل الصلاحيات).
/// </summary>
internal static partial class DatabaseInitializer
{
    /// <summary>
    /// قواعد بيانات الوحدات بترتيب تطبيق الـ Migrations: الحوكمة أولاً لأنها تُنشئ جدول التدقيق الذي تكتب فيه
    /// بقية الوحدات أثناء زرعها، ثم الهيكل والهوية، ثم الوحدات التي تعتمد عليها.
    /// </summary>
    private static readonly Type[] ModuleDatabases =
    [
        typeof(GovernanceDbContext),
        typeof(OrganizationDbContext),
        typeof(SmartRepIdentityDbContext),
        typeof(NotificationsDbContext),
        typeof(CatalogDbContext),
        typeof(CustomersDbContext),
        typeof(PlanningDbContext),
        typeof(SmartRep.Field.Infrastructure.Persistence.FieldDbContext),
        typeof(SmartRep.Inventory.Infrastructure.Persistence.InventoryDbContext),
        typeof(SmartRep.Sales.Infrastructure.Persistence.SalesDbContext),
        typeof(SmartRep.Distribution.Infrastructure.Persistence.DistributionDbContext),
        typeof(SmartRep.Profitability.Infrastructure.Persistence.ProfitabilityDbContext),
        typeof(SmartRep.Integration.Infrastructure.Persistence.IntegrationDbContext),
    ];

    public static async Task InitializeDatabaseAsync(this WebApplication app, IEnumerable<IModule> modules)
    {
        var options = app.Configuration.GetSection("Seed").Get<SeedOptions>() ?? new SeedOptions();
        if (!options.MigrateOnStartup)
        {
            return;
        }

        await using var scope = app.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var logger = services.GetRequiredService<ILogger<SeedOptions>>();
        var ct = app.Lifetime.ApplicationStopping;

        foreach (var database in ModuleDatabases)
        {
            await ((DbContext)services.GetRequiredService(database)).Database.MigrateAsync(ct);
        }

        var moduleNames = string.Join(", ", modules.Select(m => m.Name));
        LogMigrated(logger, moduleNames);

        await DocumentDatabaseAsync(services, logger, ct);

        await services.GetRequiredService<GovernanceSeeder>().SeedAsync(ct);
        var (companyId, hqBranchId) = await services.GetRequiredService<OrganizationSeeder>()
            .SeedAsync(options.CompanyCode, options.CompanyName, ct);

        var identity = services.GetRequiredService<IdentitySeeder>();
        await identity.SeedRolesAsync(ct);

        if (string.IsNullOrWhiteSpace(options.AdminPassword))
        {
            LogMissingAdminPassword(logger);
        }
        else if (await identity.EnsureUserAsync(
                     new SeedUser(options.AdminUserName, "مسؤول النظام", Roles.SystemAdmin, ScopeLevel.None, hqBranchId, null),
                     companyId,
                     options.AdminPassword,
                     mustChangePassword: !app.Environment.IsDevelopment()))
        {
            LogAdminCreated(logger, options.AdminUserName);
        }

        // مستخدمون وبيانات تجريبية لكل دور لاختبار الصلاحيات والنطاق، في التطوير فقط ولا يُنشؤون في الإنتاج أبداً
        var demo = app.Environment.IsDevelopment() && options.DemoUsers && !string.IsNullOrWhiteSpace(options.DemoPassword);
        if (demo)
        {
            await SeedDemoAsync(services, identity, companyId, hqBranchId, options.DemoPassword!, ct);
        }

        // معاملات التكلفة الأولى، ثم احتساب ربحية ما سبق من عمليات بالمحرك نفسه (يتخطى المحتسب، فهو آمن للتكرار)
        var profitability = services.GetRequiredService<SmartRep.Profitability.Infrastructure.ProfitabilitySeeder>();
        await profitability.SeedParametersAsync(companyId, demo, ct);
        await profitability.BackfillAsync(companyId, ct);
    }

    /// <summary>
    /// شركة توزيع تجريبية متكاملة: مناطق وفرق، مشرفان وأربعة مناديب، أصناف وقوائم أسعار، وعملاء بتاريخ إسناد.
    /// كل خطوة آمنة للتكرار (لا تُضاعف البيانات عند إعادة التشغيل).
    /// </summary>
    private static async Task SeedDemoAsync(
        IServiceProvider services, IdentitySeeder identity, Guid companyId, Guid hqBranchId, string password, CancellationToken ct)
    {
        var organization = services.GetRequiredService<OrganizationSeeder>();
        var structure = await organization.SeedDemoStructureAsync(companyId, hqBranchId, ct);
        var teamA = structure.Teams["TM-A"];
        var teamB = structure.Teams["TM-B"];

        SeedUser[] demoUsers =
        [
            new("gm", "المدير العام (تجريبي)", Roles.GeneralManager, ScopeLevel.Company, hqBranchId, null),
            new("finance", "المدير المالي (تجريبي)", Roles.FinanceManager, ScopeLevel.Company, hqBranchId, null),
            new("salesmgr", "مدير المبيعات (تجريبي)", Roles.SalesManager, ScopeLevel.Branch, hqBranchId, null),
            new("itadmin", "مسؤول التقنية (تجريبي)", Roles.ItAdmin, ScopeLevel.None, hqBranchId, null),
            new("sup1", "فهد الوصابي (مشرف الشمال)", Roles.FieldSupervisor, ScopeLevel.Team, hqBranchId, teamA),
            new("sup2", "ماجد الأهدل (مشرف الجنوب)", Roles.FieldSupervisor, ScopeLevel.Team, hqBranchId, teamB),
            new("rep1", "أحمد الشامي", Roles.SalesRep, ScopeLevel.Own, hqBranchId, teamA),
            new("rep2", "خالد العنسي", Roles.SalesRep, ScopeLevel.Own, hqBranchId, teamA),
            new("rep3", "سالم الحداد", Roles.SalesRep, ScopeLevel.Own, hqBranchId, teamB),
            new("rep4", "ياسر المقطري", Roles.SalesRep, ScopeLevel.Own, hqBranchId, teamB),
        ];

        foreach (var demo in demoUsers)
        {
            await identity.EnsureUserAsync(demo, companyId, password, mustChangePassword: false);
        }

        var ids = new Dictionary<string, Guid>();
        foreach (var demo in demoUsers)
        {
            ids[demo.UserName] = await identity.FindUserIdAsync(demo.UserName) ?? Guid.Empty;
        }

        await organization.AssignDemoSupervisorAsync(teamA, ids["sup1"], ct);
        await organization.AssignDemoSupervisorAsync(teamB, ids["sup2"], ct);

        var priceLists = await services.GetRequiredService<CatalogSeeder>().SeedDemoAsync(companyId, ct);

        // وسط صنعاء يخدمه مندوب من كل فريق
        DemoRep[] reps =
        [
            new(ids["rep1"], "أحمد الشامي", teamA, "T-N"),
            new(ids["rep2"], "خالد العنسي", teamA, "T-N"),
            new(ids["rep3"], "سالم الحداد", teamB, "T-S"),
            new(ids["rep4"], "ياسر المقطري", teamB, "T-S"),
            new(ids["rep2"], "خالد العنسي", teamA, "T-C"),
            new(ids["rep4"], "ياسر المقطري", teamB, "T-C"),
        ];
        await services.GetRequiredService<CustomersSeeder>()
            .SeedDemoAsync(companyId, hqBranchId, structure.Territories, reps, priceLists, ids["salesmgr"], ct);

        // الزرع يعمل بلا مستخدم، فنقرأ عملاء كل مندوب مباشرة (دون مرشح النطاق) لنبني خططهم التجريبية
        var crm = services.GetRequiredService<CustomersDbContext>();
        var assigned = await crm.Customers.IgnoreQueryFilters()
            .Where(c => c.CompanyId == companyId && c.Status == CustomerStatus.Active && c.CurrentRepId != null)
            .OrderBy(c => c.Code)
            .Select(c => new DirectoryCustomer(c.Id, c.Code, c.Name, c.Segment.ToString(), c.BranchId, c.TerritoryId, c.CurrentRepId, true, c.Latitude, c.Longitude, c.Address, c.GeofenceMeters))
            .ToListAsync(ct);
        DemoPlanRep[] planReps =
        [
            new(ids["rep1"], "أحمد الشامي", teamA, assigned.Where(c => c.CurrentRepId == ids["rep1"]).ToList()),
            new(ids["rep2"], "خالد العنسي", teamA, assigned.Where(c => c.CurrentRepId == ids["rep2"]).ToList()),
            new(ids["rep3"], "سالم الحداد", teamB, assigned.Where(c => c.CurrentRepId == ids["rep3"]).ToList()),
            new(ids["rep4"], "ياسر المقطري", teamB, assigned.Where(c => c.CurrentRepId == ids["rep4"]).ToList()),
        ];
        await services.GetRequiredService<PlanningSeeder>()
            .SeedDemoAsync(companyId, hqBranchId, planReps, (ids["sup1"], "فهد الوصابي (مشرف الشمال)"), ct);

        // المخزون: مستودع رئيسي وسيارة لكل مندوب بأرصدة افتتاحية، ثم أمين مستودع مربوط بالمستودع
        var catalog = services.GetRequiredService<CatalogDbContext>();
        var products = await catalog.Products.IgnoreQueryFilters().Where(p => p.CompanyId == companyId && p.IsActive).OrderBy(p => p.Code)
            .Select(p => new SmartRep.Inventory.Domain.Stock.ProductRef(p.Id, p.Code, p.Name, p.StandardCost)).ToListAsync(ct);
        SmartRep.Inventory.Infrastructure.DemoVanRep[] vanReps =
        [
            new(ids["rep1"], "أحمد الشامي", teamA, "1-23456"),
            new(ids["rep2"], "خالد العنسي", teamA, "1-34567"),
            new(ids["rep3"], "سالم الحداد", teamB, "1-45678"),
            new(ids["rep4"], "ياسر المقطري", teamB, "1-56789"),
        ];
        var warehouseId = await services.GetRequiredService<SmartRep.Inventory.Infrastructure.InventorySeeder>()
            .SeedDemoAsync(companyId, hqBranchId, vanReps, products, ct);
        await identity.EnsureUserAsync(
            new SeedUser("store1", "عمار الريمي (أمين المستودع)", Roles.WarehouseKeeper, ScopeLevel.Warehouse, hqBranchId, null, warehouseId),
            companyId, password, mustChangePassword: false);

        await SeedSalesHistoryAsync(services, companyId, hqBranchId, ids, teamA, teamB, ct);
        await SeedTargetHistoryAsync(services, companyId, hqBranchId, ids, teamA, teamB, ct);
        await SeedDistributionHistoryAsync(services, companyId, hqBranchId, warehouseId, ct);
    }

    /// <summary>
    /// تاريخ قناة الموزعين والوكلاء 75 يوماً (FR-15): الموزع الأكبر مسحوبات بأعلى خصم وحافز وأبطأ سداد وأكثر حملات،
    /// والثاني منتظم، والوكيل صغير الحجم سريع السداد — فيظهر في الربحية الفرق بين حجم المسحوبات وصافي الربح (FR-26/27).
    /// </summary>
    private static async Task SeedDistributionHistoryAsync(IServiceProvider services, Guid companyId, Guid hqBranchId, Guid warehouseId, CancellationToken ct)
    {
        var crm = services.GetRequiredService<CustomersDbContext>();
        var partners = await crm.Partners.IgnoreQueryFilters().Include(p => p.Tiers)
            .Where(p => p.CompanyId == companyId && p.IsActive)
            .OrderBy(p => p.Kind == SmartRep.Customers.Domain.Partners.PartnerKind.Agent).ThenBy(p => p.Code)
            .ToListAsync(ct);
        if (partners.Count == 0)
        {
            return;
        }

        var catalog = services.GetRequiredService<CatalogDbContext>();
        var products = await (from line in catalog.PriceListLines.IgnoreQueryFilters()
                              join list in catalog.PriceLists.IgnoreQueryFilters() on line.PriceListId equals list.Id
                              join product in catalog.Products.IgnoreQueryFilters() on line.ProductId equals product.Id
                              where list.CompanyId == companyId && list.IsDefault && product.IsActive
                              select new SmartRep.Distribution.Infrastructure.DemoChannelProduct(
                                  product.Id, product.Code, product.Name, product.Category, product.Unit, line.Price, product.TaxRate, product.StandardCost))
                             .ToListAsync(ct);
        var branchCode = await services.GetRequiredService<OrganizationDbContext>().Branches.IgnoreQueryFilters()
            .Where(b => b.Id == hqBranchId).Select(b => b.Code).FirstAsync(ct);

        DirectoryPartner Directory(SmartRep.Customers.Domain.Partners.Partner p) => new(
            p.Id, p.CompanyId, p.BranchId, p.Code, p.Name, p.Kind.ToString(), p.TerritoryId, p.TradeDiscountPercent, p.PaymentTermDays, p.CreditLimit,
            p.IsActive, p.ContractStart, p.ContractEnd, p.Tiers.OrderBy(t => t.MinQuantity).Select(t => new DirectoryIncentiveTier(t.MinQuantity, t.BonusPercent)).ToList());

        // السلوك حسب الترتيب (الموزعون أولاً ثم الوكلاء): الموزع الأول كبير بطيء السداد كثير الحملات، والثاني منتظم،
        // والوكيل صغير سريع السداد. الترتيب بالرمز وحده يقدّم الوكيل (A-) على الموزعين (D-)
        var behaviours = new (int Every, int Units, int Late, int Campaigns)[] { (4, 1100, 25, 2), (6, 700, 5, 1), (7, 280, 0, 0) };
        var demo = partners.Select((p, i) =>
        {
            var b = behaviours[Math.Min(i, behaviours.Length - 1)];
            return new SmartRep.Distribution.Infrastructure.DemoChannelPartner(Directory(p), b.Every, b.Units, b.Late, b.Campaigns);
        }).ToList();

        await services.GetRequiredService<SmartRep.Distribution.Infrastructure.DistributionSeeder>().SeedDemoAsync(
            companyId, branchCode, warehouseId, demo, products, DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3)), ct);
    }

    /// <summary>
    /// تاريخ مبيعات 95 يوماً (فواتير وسندات ومرتجعات) لتظهر الذمم وأعمارها واللوحات بشكل واقعي.
    /// مندوب «كريم» (ياسر) يمنح خصومات أعلى فيبيع كثيراً بهامش أقل — حالة يكشفها تحليل الربحية لاحقاً.
    /// </summary>
    private static async Task SeedSalesHistoryAsync(
        IServiceProvider services, Guid companyId, Guid hqBranchId, Dictionary<string, Guid> ids, Guid teamA, Guid teamB, CancellationToken ct)
    {
        var crm = services.GetRequiredService<CustomersDbContext>();
        var customers = await crm.Customers.IgnoreQueryFilters()
            .Where(c => c.CompanyId == companyId && c.Status == CustomerStatus.Active && c.CurrentRepId != null)
            .OrderBy(c => c.Code)
            .Select(c => new { c.CurrentRepId, Customer = new SmartRep.Sales.Infrastructure.DemoSalesCustomer(c.Id, c.Code, c.Name, c.BranchId, c.PriceListId, c.CreditLimit, c.PaymentTermDays) })
            .ToListAsync(ct);

        var catalog = services.GetRequiredService<CatalogDbContext>();
        var lines = await (from line in catalog.PriceListLines.IgnoreQueryFilters()
                           join product in catalog.Products.IgnoreQueryFilters() on line.ProductId equals product.Id
                           where product.CompanyId == companyId && product.IsActive
                           select new { line.PriceListId, Info = new SmartRep.Sales.Domain.Pricing.PriceInfo(
                               product.Id, product.Code, product.Name, product.Category, product.Unit, line.Price, line.MinPrice, product.TaxRate, product.StandardCost) })
                          .ToListAsync(ct);
        var defaultList = await catalog.PriceLists.IgnoreQueryFilters().Where(l => l.CompanyId == companyId && l.IsDefault).Select(l => l.Id).FirstOrDefaultAsync(ct);
        var rules = await catalog.DiscountRules.IgnoreQueryFilters().Where(r => r.CompanyId == companyId && r.IsActive)
            .Select(r => new SmartRep.Sales.Domain.Pricing.QuantityRule(r.Name, r.Target.ToString(), r.Category, r.ProductId, r.MinQuantity, r.DiscountPercent))
            .ToListAsync(ct);
        var branchCode = await services.GetRequiredService<OrganizationDbContext>().Branches.IgnoreQueryFilters()
            .Where(b => b.Id == hqBranchId).Select(b => b.Code).FirstAsync(ct);

        SmartRep.Sales.Infrastructure.DemoSalesRep Rep(string user, string name, Guid team, decimal habit, int daily) =>
            new(ids[user], name, team, customers.Where(c => c.CurrentRepId == ids[user]).Select(c => c.Customer).ToList(), habit, daily);

        await services.GetRequiredService<SmartRep.Sales.Infrastructure.SalesSeeder>().SeedDemoAsync(
            companyId,
            branchCode,
            [Rep("rep1", "أحمد الشامي", teamA, 0.5m, 3), Rep("rep2", "خالد العنسي", teamA, 1m, 4), Rep("rep3", "سالم الحداد", teamB, 0.5m, 3), Rep("rep4", "ياسر المقطري", teamB, 3m, 4)],
            lines.GroupBy(l => l.PriceListId).ToDictionary(g => g.Key, g => (IReadOnlyList<SmartRep.Sales.Domain.Pricing.PriceInfo>)g.Select(x => x.Info).ToList()),
            defaultList,
            rules,
            DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3)),
            ct);
    }

    /// <summary>
    /// أهداف شهرية واقعية مبنية على مبيعات الشهر السابق لكل مندوب حسب الفئة، بسياسة هامش كما يضعها مدير المبيعات:
    /// دفع الفئات الأعلى هامشاً (+15%)، ونمو معتدل للمتوسطة (+5%)، وتخفيف منخفضة الهامش (−3%). يضعها مشرف الفريق
    /// ويعتمدها مدير المبيعات. تُزرع للشهر السابق (حكم نهائي في كشف التحايل FR-28) وللجاري (هدف آخر مندوب مسودة)،
    /// بشرط أن يغطي تاريخ المبيعات شهر الأساس كاملاً. لا يمس أهدافاً موجودة.
    /// </summary>
    private static async Task SeedTargetHistoryAsync(
        IServiceProvider services, Guid companyId, Guid hqBranchId, Dictionary<string, Guid> ids, Guid teamA, Guid teamB, CancellationToken ct)
    {
        var sales = services.GetRequiredService<SmartRep.Sales.Infrastructure.Persistence.SalesDbContext>();
        var firstSale = await sales.Invoices.IgnoreQueryFilters()
            .Where(i => i.CompanyId == companyId && i.Status == SmartRep.Sales.Domain.Invoices.InvoiceStatus.Posted)
            .MinAsync(i => (DateOnly?)i.InvoiceDate, ct);
        if (firstSale is null)
        {
            return;
        }

        var supervisors = new Dictionary<Guid, SmartRep.Planning.Domain.RoutePlans.Person>
        {
            [teamA] = new(ids["sup1"], "فهد الوصابي (مشرف الشمال)"),
            [teamB] = new(ids["sup2"], "ماجد الأهدل (مشرف الجنوب)"),
        };
        (string User, string Name, Guid Team)[] reps =
            [("rep1", "أحمد الشامي", teamA), ("rep2", "خالد العنسي", teamA), ("rep3", "سالم الحداد", teamB), ("rep4", "ياسر المقطري", teamB)];
        var approver = new SmartRep.Planning.Domain.RoutePlans.Person(ids["salesmgr"], "مدير المبيعات (تجريبي)");
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3));
        var current = new DateOnly(today.Year, today.Month, 1);

        foreach (var month in new[] { current.AddMonths(-1), current })
        {
            var baseMonth = month.AddMonths(-1);
            if (baseMonth < firstSale.Value)
            {
                continue;
            }

            var baseEnd = baseMonth.AddMonths(1);
            var rows = await (from l in sales.InvoiceLines.IgnoreQueryFilters()
                              join i in sales.Invoices.IgnoreQueryFilters() on l.InvoiceId equals i.Id
                              where i.CompanyId == companyId && i.Status == SmartRep.Sales.Domain.Invoices.InvoiceStatus.Posted
                                    && i.InvoiceDate >= baseMonth && i.InvoiceDate < baseEnd
                              group l by new { i.RepId, l.Category } into g
                              select new { g.Key.RepId, g.Key.Category, Net = g.Sum(x => x.NetAmount), Cost = g.Sum(x => x.CostAmount), Qty = g.Sum(x => x.Quantity) })
                             .ToListAsync(ct);
            var total = rows.Sum(r => r.Net);
            if (total <= 0)
            {
                continue;
            }

            var average = (total - rows.Sum(r => r.Cost)) / total;
            var margins = rows.GroupBy(r => r.Category).ToDictionary(g => g.Key, g =>
            {
                var net = g.Sum(x => x.Net);
                return net == 0 ? 0 : (net - g.Sum(x => x.Cost)) / net;
            });
            decimal Growth(string category) =>
                margins[category] >= average + 0.02m ? 1.15m : margins[category] <= average - 0.01m ? 0.97m : 1.05m;

            var targets = reps
                .Select(r => new DemoTarget(
                    new SmartRep.Planning.Domain.RoutePlans.Person(ids[r.User], r.Name), r.Team, supervisors[r.Team],
                    rows.Where(x => x.RepId == ids[r.User] && x.Net > 0)
                        .Select(x => new SmartRep.Planning.Domain.Targets.MixInput(
                            x.Category, Math.Round(x.Net * Growth(x.Category) / 10_000) * 10_000, Math.Round(x.Qty * Growth(x.Category))))
                        .ToList(),
                    $"مبني على مبيعات {baseMonth:yyyy-MM} بسياسة الهامش"))
                .Where(t => t.Mix.Count > 0)
                .ToList();
            await services.GetRequiredService<PlanningSeeder>()
                .SeedTargetsAsync(companyId, hqBranchId, month, targets, approver, leaveLastDraft: month == current, ct);
        }
    }

    /// <summary>
    /// يكتب الوصف العربي لكل schema وجدول وعمود في القاعدة (MS_Description) من تعليقات الكود، بعد الـ Migrations.
    /// آمن للتكرار: يحدّث ما تغيّر فقط. ما بقي بلا وصف يُسجَّل تحذيراً ليُستكمل تعليقه في الكود.
    /// </summary>
    private static async Task DocumentDatabaseAsync(IServiceProvider services, ILogger logger, CancellationToken ct)
    {
        var written = 0;
        var missing = new List<string>();
        foreach (var database in ModuleDatabases)
        {
            var context = (DbContext)services.GetRequiredService(database);
            var result = await SchemaDocumentation.SyncAsync(context, ((IModuleDbContext)context).Schema, ct);
            written += result.Written;
            missing.AddRange(result.Missing);
        }

        LogDocumented(logger, written);
        if (missing.Count > 0)
        {
            LogUndocumented(logger, missing.Count, string.Join(", ", missing));
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Database documentation synced: {Written} descriptions written or updated")]
    private static partial void LogDocumented(ILogger logger, int written);

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Count} database objects have no Arabic description; add /// comments: {Objects}")]
    private static partial void LogUndocumented(ILogger logger, int count, string objects);

    [LoggerMessage(Level = LogLevel.Information, Message = "Database migrated for modules: {Modules}")]
    private static partial void LogMigrated(ILogger logger, string modules);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Seed:AdminPassword is not configured; the initial admin user was not created. Set it with dotnet user-secrets.")]
    private static partial void LogMissingAdminPassword(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "Initial admin user '{UserName}' created.")]
    private static partial void LogAdminCreated(ILogger logger, string userName);
}
