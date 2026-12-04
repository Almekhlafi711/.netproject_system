using Microsoft.Extensions.DependencyInjection;
using SmartRep.Integration.Application.CompanySystems;
using SmartRep.Integration.Application.Sync;

namespace SmartRep.IntegrationTests.Conformance;

/// <summary>
/// ما يحاكيه الهدف من تعديلات موظفي الشركة على مسار، ليُختبر وصولها. كل دالة تعيد المعرّف الخارجي للسجل الذي غيّرته.
/// <see cref="Deactivate"/> فارغ لنوع لا يُعطَّل (كملف الشركة: سجل واحد).
/// </summary>
public sealed record FeedHooks(Func<CancellationToken, Task<string>> Change, Func<CancellationToken, Task<string>>? Deactivate);

/// <summary>
/// حمولات مورد إرسال: <see cref="Valid"/> يقبلها الهدف (جديدة في كل استدعاء)، و<see cref="Rejected"/> يرفضها لمحتواها.
/// و<see cref="Created"/> (إن أمكن الهدف) عدد المستندات التي أنشأها لمفتاح منع تكرار.
/// </summary>
public sealed record SendHooks(Func<object> Valid, Func<object> Rejected, Func<Guid, CancellationToken, Task<int>>? Created);

/// <summary>
/// نظام شركة تُجرى عليه اختبارات التوافق (F0.7): المنفذ مبنياً من إعداد يختار المحوّل وطريقة المصادقة، كما يُبنى في
/// المنصة، وما يلزم لتغيير بيانات الهدف. المحاكي هدف؛ ومحوّل جديد يُضاف له هدف بإعداده (وبيئة تجريبية من نظام الشركة إن
/// وُجدت) ويجتاز الاختبارات نفسها.
/// </summary>
public abstract class ConformanceTarget : IAsyncDisposable
{
    private readonly List<ServiceProvider> _providers = [];
    private ICompanySystemsClient? _client;
    private ICompanySystemsClient? _wrongCredentials;

    /// <summary>المنفذ بالإعداد الصحيح.</summary>
    public ICompanySystemsClient Client => _client ??= Build(Settings(validCredentials: true));

    /// <summary>المنفذ نفسه بمفتاح خاطئ.</summary>
    public ICompanySystemsClient ClientWithWrongCredentials => _wrongCredentials ??= Build(Settings(validCredentials: false));

    /// <summary>نظام متروك بلا عنوان في الإعداد.</summary>
    public abstract string UnconfiguredSystem { get; }

    /// <summary>تعديلات كل مسار في <see cref="SyncFeedCatalog.Contract"/>.</summary>
    public abstract IReadOnlyDictionary<string, FeedHooks> Feeds { get; }

    /// <summary>حمولات كل مورد في <c>OutboundResources</c>، باسمه.</summary>
    public abstract IReadOnlyDictionary<string, SendHooks> Sends { get; }

    /// <summary>قسم <c>CompanySystems</c> بمفاتيح <see cref="PlatformCompanySystems.Key"/>.</summary>
    protected abstract IReadOnlyDictionary<string, string?> Settings(bool validCredentials);

    /// <summary>ما يضيفه الهدف إلى خدمات المنصة: توجيه HTTP إلى الهدف، أو تسجيل محوّله.</summary>
    protected virtual void ConfigureServices(IServiceCollection services)
    {
    }

    public async ValueTask DisposeAsync()
    {
        await DisposeAsyncCore();
        GC.SuppressFinalize(this);
    }

    /// <summary>ما يحرره الهدف مع خدمات المنصة (المحاكي مثلاً).</summary>
    protected virtual async ValueTask DisposeAsyncCore()
    {
        foreach (var provider in _providers)
        {
            await provider.DisposeAsync();
        }
    }

    private ICompanySystemsClient Build(IReadOnlyDictionary<string, string?> settings)
    {
        var provider = PlatformCompanySystems.Build(settings, ConfigureServices);
        _providers.Add(provider);
        return provider.GetRequiredService<ICompanySystemsClient>();
    }
}
