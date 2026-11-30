using Hangfire;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using SmartRep.Application.Abstractions;
using SmartRep.Application.Abstractions.Directory;
using SmartRep.Application.Abstractions.Integration;
using SmartRep.Application.Abstractions.Integration.Contracts;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Identity.Application.Abstractions;
using SmartRep.Identity.Application.Auth;
using SmartRep.Identity.Domain.Users;
using SmartRep.Identity.Infrastructure.Authentication;
using SmartRep.Identity.Infrastructure.Persistence;
using SmartRep.Identity.Infrastructure.Services;
using SmartRep.Identity.Presentation;
using SmartRep.Infrastructure.Common.Modules;
using SmartRep.Infrastructure.Common.Persistence;

namespace SmartRep.Identity.Infrastructure;

/// <summary>
/// تسجيل وحدة الهوية: ASP.NET Core Identity، والمصادقة بـ JWT، والتحقق من بصمة الأمان مع كل طلب.
/// </summary>
public sealed class IdentityModule : IModule
{
    public string Name => SmartRepIdentityDbContext.SchemaName;

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<SmartRepIdentityDbContext>(configuration, SmartRepIdentityDbContext.SchemaName);
        services.AddScoped<IIdentityDbContext>(sp => sp.GetRequiredService<SmartRepIdentityDbContext>());

        services.AddIdentityCore<AppUser>(options =>
            {
                // سياسة كلمات المرور (توصيات NIST الحديثة: الطول أهم من التعقيد)
                options.Password.RequiredLength = 10;
                options.Password.RequireDigit = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;
                options.Password.RequiredUniqueChars = 4;

                // قفل الحساب بعد 5 محاولات فاشلة لمدة 15 دقيقة (حماية من التخمين)
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
                options.Lockout.AllowedForNewUsers = true;

                options.User.RequireUniqueEmail = false;
            })
            .AddRoles<AppRole>()
            .AddEntityFrameworkStores<SmartRepIdentityDbContext>()
            .AddErrorDescriber<ArabicIdentityErrorDescriber>()
            .AddDefaultTokenProviders();

        ConfigureJwt(services, configuration);

        services.AddScoped<TokenIssuer>();
        services.AddScoped<Application.Access.EffectivePermissions>();
        services.AddScoped<Application.Users.AccessRules>();

        // مندوبو المبيعات من الـ ERP (ADR-0007، الوحدة 2) وأثرهم على الحسابات المربوطة
        services.AddScoped<Application.Salespersons.RepAccountSync>();
        services.AddScoped<IReplicaApplier<SalespersonRecord>, Application.Salespersons.SalespersonReplica>();

        // عقد بين الوحدات: دليل المستخدمين للمراسلات وغيرها
        services.AddScoped<IUserDirectory, UserDirectory>();
        services.AddScoped<Application.Staffing.StaffingService>();
        services.AddScoped<Application.Staffing.StaffingEffects>();
        services.AddScoped<IdentitySeeder>();
        services.AddApplicationHandlers(Application.AssemblyReference.Assembly);
    }

    public void ConfigureJobs(IRecurringJobManager jobs)
    {
        jobs.AddOrUpdate<Jobs.IdentityJobs>("identity:expire-grants", j => j.ExpirePermissionGrantsAsync(CancellationToken.None), Cron.Hourly());

        // 01:30 UTC = 04:30 بتوقيت اليمن
        jobs.AddOrUpdate<Jobs.IdentityJobs>("identity:cleanup-refresh-tokens", j => j.CleanupRefreshTokensAsync(CancellationToken.None), "30 1 * * *");
    }

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        AuthEndpoints.Map(app);
        IdentityEndpoints.Map(app);
        StaffingEndpoints.Map(app);
    }

    private static void ConfigureJwt(IServiceCollection services, IConfiguration configuration)
    {
        // الإعدادات تُتحقق عند بدء التشغيل: الخادم لا يعمل أصلاً بمفتاح توقيع ناقص
        services.AddOptions<JwtOptions>()
            .Bind(configuration.GetSection(JwtOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddSingleton<ITokenService, JwtTokenService>();
        services.AddSingleton<TokenStampValidator>();
        services.AddSingleton<ISecurityStampCache>(sp => sp.GetRequiredService<TokenStampValidator>());

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();

        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtOptions>>((options, jwtOptions) =>
            {
                var jwt = jwtOptions.Value;

                // نُبقي أسماء الـ Claims كما هي في التوكن (sub, role, perm) بدل تحويلها لأسماء XML الطويلة
                options.MapInboundClaims = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwt.Issuer,
                    ValidateAudience = true,
                    ValidAudience = jwt.Audience,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = JwtTokenService.CreateSigningKey(jwt.SigningKey),
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    ValidateLifetime = true,

                    // سماحية صغيرة لاختلاف ساعات الأجهزة (الافتراضي 5 دقائق كبير جداً)
                    ClockSkew = TimeSpan.FromSeconds(30),
                    NameClaimType = "name",
                    RoleClaimType = "role",
                };

                options.Events = new JwtBearerEvents
                {
                    // WebSocket لا يدعم ترويسة Authorization من المتصفح، فيُمرَّر التوكن في الرابط
                    // لمسارات SignalR فقط (/hubs)، وتبقى بقية الـ API بالترويسة حصراً
                    OnMessageReceived = context =>
                    {
                        var token = context.Request.Query["access_token"];
                        if (!string.IsNullOrEmpty(token) && context.HttpContext.Request.Path.StartsWithSegments("/hubs"))
                        {
                            context.Token = token;
                        }

                        return Task.CompletedTask;
                    },

                    // بعد التحقق من التوقيع: نتحقق أن بصمة الأمان ما زالت سارية (المستخدم لم يُوقف ولم تتغير صلاحياته)
                    OnTokenValidated = async context =>
                    {
                        var principal = context.Principal!;
                        var validator = context.HttpContext.RequestServices.GetRequiredService<TokenStampValidator>();
                        var valid = Guid.TryParse(principal.FindFirst("sub")?.Value, out var userId)
                                    && await validator.IsValidAsync(
                                        userId,
                                        principal.FindFirst(SmartRepClaimTypes.SecurityStamp)?.Value,
                                        context.HttpContext.RequestAborted);
                        if (!valid)
                        {
                            context.Fail("Security stamp is no longer valid.");
                            return;
                        }

                        // توكن يحمل صلاحية إضافية مؤقتة يُرفض عند نهايتها تماماً، دون سماحية اختلاف الساعات (ADR-0006)
                        if (long.TryParse(principal.FindFirst(SmartRepClaimTypes.PermissionsUntil)?.Value, out var until)
                            && context.HttpContext.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow().ToUnixTimeSeconds() >= until)
                        {
                            context.Fail("Temporary permissions in this token have ended.");
                        }
                    },

                    // ردود 401 و 403 بصيغة ProblemDetails عربية بدل رد فارغ
                    OnChallenge = async context =>
                    {
                        context.HandleResponse();
                        await WriteProblemAsync(context.HttpContext, StatusCodes.Status401Unauthorized,
                            "يلزم تسجيل الدخول", "الجلسة غير موجودة أو منتهية. يرجى تسجيل الدخول.");
                    },
                    OnForbidden = context => WriteProblemAsync(context.HttpContext, StatusCodes.Status403Forbidden,
                        "لا تملك الصلاحية", "حسابك لا يملك صلاحية تنفيذ هذه العملية."),
                };
            });
    }

    private static Task WriteProblemAsync(HttpContext http, int status, string title, string detail)
    {
        http.Response.StatusCode = status;
        return Results.Problem(statusCode: status, title: title, detail: detail).ExecuteAsync(http);
    }
}
