using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmartRep.Application.Abstractions;
using SmartRep.Infrastructure.Common.Modules;
using SmartRep.Infrastructure.Common.Persistence;
using SmartRep.Notifications.Application.Abstractions;
using SmartRep.Notifications.Infrastructure.Persistence;
using SmartRep.Notifications.Infrastructure.Realtime;
using SmartRep.Notifications.Presentation;

namespace SmartRep.Notifications.Infrastructure;

/// <summary>
/// تسجيل وحدة Notifications (الإشعارات والمراسلات الداخلية وملاحظات المشرف (SignalR)).
/// هيكل جاهز: يُضاف إلى قائمة الوحدات في Program.cs عند بدء بنائها في الدورة S3،
/// مع أول Migration لها.
/// </summary>
public sealed class NotificationsModule : IModule
{
    public string Name => NotificationsDbContext.SchemaName;

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<NotificationsDbContext>(configuration, NotificationsDbContext.SchemaName);
        services.AddScoped<INotificationsDbContext>(sp => sp.GetRequiredService<NotificationsDbContext>());
        services.AddApplicationHandlers(Application.AssemblyReference.Assembly);

        // الاتصال اللحظي: SignalR + تتبع المتصلين + الدفع من حالات الاستخدام
        services.AddSignalR();
        services.AddSingleton<PresenceTracker>();
        services.AddScoped<IMessagingRealtime, SignalRMessagingRealtime>();
        services.AddScoped<SmartRep.Application.Abstractions.Notifications.INotifier, Notifier>();
        services.AddScoped<SmartRep.Application.Abstractions.Notifications.ISessionSignal, SessionSignal>();
    }

    public void MapEndpoints(IEndpointRouteBuilder app) => NotificationsEndpoints.Map(app);

    public void MapHubs(IEndpointRouteBuilder app) => app.MapHub<NotificationsHub>("/hubs/notifications");
}
