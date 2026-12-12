using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using SmartRep.Application.Abstractions.Integration;
using SmartRep.Integration.Application.CompanySystems;

namespace SmartRep.Integration.Infrastructure.CompanySystems;

/// <summary>
/// المحوّل HTTP لعقد التكامل v1 (ADR-0004)، باسم <c>http-v1</c> (F0.7): يخاطب أي نظام يلتزم بالعقد المنشور في
/// <c>docs/integration/contract/v1</c>. لكل نظام عميل HTTP مُدار باسمه، بعنوانه ومصادقته (<see cref="CompanySystemAuth"/>)،
/// عليه مرونة قياسية: مهلة لكل محاولة، وإعادة بتأخير متزايد، وقاطع دائرة يوقف الطلبات مؤقتاً عن نظام متعطل فلا نُغرقه
/// ولا ننتظره بلا داع.
///
/// صيغة العقد:
///  - الجلب:  GET {resource}?limit=&amp;changedSince=&amp;cursor=  ←  { "items": [...], "nextCursor": "..." | null }
///  - الإرسال: POST {path} بالرأس Idempotency-Key  ←  2xx { "reference": "..." }، والرفض ProblemDetails بحالة 4xx
///  - قراءة سجل: GET {path}  ←  2xx بجسم السجل (F7.5: الرصيد اللحظي)
///  - الفحص:  GET ping
/// </summary>
public sealed class HttpCompanySystemsClient(IHttpClientFactory httpClients, IOptions<CompanySystemsOptions> options) : ICompanySystemsClient
{
    public const string ProviderName = "http-v1";
    public const string ClientNamePrefix = "company:";
    public const string IdempotencyHeader = "Idempotency-Key";

    /// <summary>المحوّل كما يُسجَّل: طريقتا المصادقة بالمفتاح اللتان يقبلهما العقد.</summary>
    public static CompanySystemProvider Provider { get; } = new(ProviderName, [CompanySystemAuth.ApiKey, CompanySystemAuth.Bearer]);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly TimeSpan HealthTimeout = TimeSpan.FromSeconds(3);

    public static string ClientName(string system) => ClientNamePrefix + system;

    /// <summary>مضبوط = عنوان مطلق صالح. القيمة الفارغة في الإعدادات تعني «غير مضبوط» صراحةً (تعطيل نظام في بيئة ما).</summary>
    public bool IsConfigured(string system) =>
        options.Value.Systems.TryGetValue(system, out var endpoint) && endpoint.BaseUrl is { IsAbsoluteUri: true };

    public async Task<ChangePage<TRecord>> GetChangesAsync<TRecord>(string system, string resource, ChangeQuery query, CancellationToken cancellationToken)
        where TRecord : ExternalRecord
    {
        var url = new StringBuilder(resource).Append("?limit=").Append(query.Limit.ToString(CultureInfo.InvariantCulture));
        if (query.SinceUtc is { } since)
        {
            url.Append("&changedSince=").Append(Uri.EscapeDataString(since.ToString("O", CultureInfo.InvariantCulture)));
        }

        if (!string.IsNullOrEmpty(query.Cursor))
        {
            url.Append("&cursor=").Append(Uri.EscapeDataString(query.Cursor));
        }

        try
        {
            using var response = await Client(system).GetAsync(new Uri(url.ToString(), UriKind.Relative), cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                throw new CompanySystemException(system, $"رد {(int)response.StatusCode} على {resource}: {await ReasonAsync(response, cancellationToken)}");
            }

            var page = await response.Content.ReadFromJsonAsync<ChangePageDto<TRecord>>(Json, cancellationToken)
                ?? throw new CompanySystemException(system, $"رد فارغ على {resource}");
            return new ChangePage<TRecord>(page.Items ?? [], string.IsNullOrEmpty(page.NextCursor) ? null : page.NextCursor);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (CompanySystemException)
        {
            throw;
        }
#pragma warning disable CA1031 // كل فشل في النقل أو الصيغة يُوحَّد في استثناء واحد يسجله المنسّق ولا يُسقط المهمة
        catch (Exception ex)
#pragma warning restore CA1031
        {
            throw new CompanySystemException(system, ex.GetBaseException().Message, ex);
        }
    }

    public async Task<TResponse> GetAsync<TResponse>(string system, string path, CancellationToken cancellationToken)
        where TResponse : class
    {
        try
        {
            using var response = await Client(system).GetAsync(new Uri(path, UriKind.Relative), cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                throw new CompanySystemException(system, $"رد {(int)response.StatusCode} على {path}: {await ReasonAsync(response, cancellationToken)}");
            }

            return await response.Content.ReadFromJsonAsync<TResponse>(Json, cancellationToken)
                ?? throw new CompanySystemException(system, $"رد فارغ على {path}");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (CompanySystemException)
        {
            throw;
        }
#pragma warning disable CA1031 // كل فشل في النقل أو الصيغة يُوحَّد في استثناء واحد
        catch (Exception ex)
#pragma warning restore CA1031
        {
            throw new CompanySystemException(system, ex.GetBaseException().Message, ex);
        }
    }

    public async Task<SendOutcome> SendAsync(string system, string path, Guid idempotencyKey, string payloadJson, CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(path, UriKind.Relative))
            {
                Content = new StringContent(payloadJson, Encoding.UTF8, "application/json"),
            };
            request.Headers.Add(IdempotencyHeader, idempotencyKey.ToString());
            using var response = await Client(system).SendAsync(request, cancellationToken);

            if (response.IsSuccessStatusCode)
            {
                var accepted = await response.Content.ReadFromJsonAsync<SendResponseDto>(Json, cancellationToken);
                return SendOutcome.Accepted(accepted?.Reference ?? string.Empty);
            }

            var reason = $"رد {(int)response.StatusCode}: {await ReasonAsync(response, cancellationToken)}";
            return IsContentRejection(response.StatusCode) ? SendOutcome.Rejected(reason) : SendOutcome.Transient(reason);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
#pragma warning disable CA1031 // الإرسال لا يرمي: الانقطاع والمهلة وقاطع الدائرة كلها فشل مؤقت يُعاد لاحقاً
        catch (Exception ex)
#pragma warning restore CA1031
        {
            return SendOutcome.Transient(ex.GetBaseException().Message);
        }
    }

    public async Task<SystemHealth> CheckAsync(string system, CancellationToken cancellationToken)
    {
        if (!IsConfigured(system))
        {
            return new SystemHealth(system, false, false, null, "الاتصال غير مضبوط في الإعدادات");
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(HealthTimeout);
        var watch = Stopwatch.StartNew();
        try
        {
            using var response = await Client(system).GetAsync(new Uri("ping", UriKind.Relative), timeout.Token);
            var latency = (int)watch.ElapsedMilliseconds;
            return response.IsSuccessStatusCode
                ? new SystemHealth(system, true, true, latency, null)
                : new SystemHealth(system, true, false, latency, $"رد {(int)response.StatusCode}");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
#pragma warning disable CA1031 // نعرض حالة الاتصال فقط
        catch (Exception ex)
#pragma warning restore CA1031
        {
            var error = ex is OperationCanceledException ? $"لم يستجب خلال {HealthTimeout.TotalSeconds:0} ثوانٍ" : ex.GetBaseException().Message;
            return new SystemHealth(system, true, false, null, error);
        }
    }

    private HttpClient Client(string system) => httpClients.CreateClient(ClientName(system));

    /// <summary>
    /// رفض بسبب المحتوى: 400 و404 و409 و422. إعادة الإرسال كما هو لن تغيّر النتيجة. أما 401/403 (مفتاح خاطئ أو منتهٍ)
    /// و408/429 و5xx فمؤقتة: تُعاد آلياً، وتنجح حين يُصحَّح الإعداد أو يعود النظام.
    /// </summary>
    private static bool IsContentRejection(HttpStatusCode status) =>
        status is HttpStatusCode.BadRequest or HttpStatusCode.NotFound or HttpStatusCode.Conflict or HttpStatusCode.UnprocessableEntity;

    /// <summary>سبب الرد بصيغة ProblemDetails إن وُجد، وإلا أول 300 حرف من النص.</summary>
    private static async Task<string> ReasonAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        try
        {
            var problem = JsonSerializer.Deserialize<ProblemDto>(body, Json);
            var text = problem?.Detail ?? problem?.Title;
            if (!string.IsNullOrWhiteSpace(text))
            {
                return text;
            }
        }
        catch (JsonException)
        {
            // ليس JSON: نعرض النص كما هو
        }

        return body.Length > 300 ? body[..300] : body;
    }

    private sealed record ChangePageDto<TRecord>(List<TRecord>? Items, string? NextCursor);

    private sealed record SendResponseDto(string? Reference);

    private sealed record ProblemDto(string? Title, string? Detail);
}
