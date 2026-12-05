using System.Text.Json.Serialization.Metadata;
using SmartRep.Application.Abstractions;
using SmartRep.Catalog.Infrastructure;
using SmartRep.Customers.Infrastructure;
using SmartRep.Field.Infrastructure;
using SmartRep.Governance.Infrastructure;
using SmartRep.Identity.Infrastructure;
using SmartRep.Infrastructure.Common;
using SmartRep.Infrastructure.Common.Modules;
using SmartRep.Infrastructure.Common.Security;
using SmartRep.Inventory.Infrastructure;
using SmartRep.Notifications.Infrastructure;
using SmartRep.Organization.Infrastructure;
using SmartRep.Planning.Infrastructure;

namespace SmartRep.Api.Extensions;

/// <summary>
/// جذر التركيب: الوحدات وخدماتها المشتركة في مكان واحد. يستخدمه الخادم، وأداة بيانات العرض (SmartRep.DemoData) لتعمل
/// بالخدمات نفسها تماماً دون أن تحمل الخادمُ أي شيفرة عرض.
/// </summary>
public static class CompositionExtensions
{
    /// <summary>
    /// وحدات النظام. إضافة وحدة جديدة = سطر واحد هنا. الترتيب مهم لإنشاء الجداول:
    /// الحوكمة أولاً (تملك جدول التدقيق الذي تكتب فيه كل الوحدات).
    /// </summary>
    public static IModule[] CreateModules() =>
    [
        new GovernanceModule(),
        new OrganizationModule(),
        new IdentityModule(),
        new NotificationsModule(),
        new CatalogModule(),
        new CustomersModule(),
        new PlanningModule(),
        new FieldModule(),
        new InventoryModule(),
        new SmartRep.Sales.Infrastructure.SalesModule(),
        new SmartRep.Distribution.Infrastructure.DistributionModule(),
        new SmartRep.Profitability.Infrastructure.ProfitabilityModule(),
        new SmartRep.Integration.Infrastructure.IntegrationModule(),
    ];

    /// <summary>يسجّل الوحدات وكل خدمات المنصة، ويعيد الوحدات لربط نقاطها ومهامها لاحقاً.</summary>
    public static IModule[] AddSmartRep(this WebApplicationBuilder builder)
    {
        var modules = CreateModules();

        builder.Services.AddInfrastructureCommon(builder.Configuration);
        foreach (var module in modules)
        {
            module.Register(builder.Services, builder.Configuration);
        }

        // بعد تسجيل كل المعالجات: نلفها بمغلِّفات التحقق والتسجيل
        builder.Services.DecorateApplicationHandlers();

        // القيم النصية للأنواع المعدودة في JSON ("Urgent" بدل 2): أوضح للواجهات ولا تنكسر بإعادة ترتيب القيم.
        // وحقول التكلفة تُحذف من الاستجابة لمن لا يملك catalog.cost.read (F3.13)
        builder.Services.ConfigureHttpJsonOptions(options =>
        {
            options.SerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter());
            options.SerializerOptions.TypeInfoResolver = (options.SerializerOptions.TypeInfoResolver ?? new DefaultJsonTypeInfoResolver())
                .WithAddedModifier(CostDataFilter.Apply);
        });

        builder.Services
            .AddApiSecurity(builder.Configuration)
            .AddApiDocumentation()
            .AddObservability(builder.Configuration)
            .AddBackgroundJobs(builder.Configuration);

        return modules;
    }
}
