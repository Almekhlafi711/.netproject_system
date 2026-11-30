using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using SmartRep.IntegrationTests.Infrastructure;

namespace SmartRep.IntegrationTests.Security;

/// <summary>
/// مسح التفويض والنطاق (المرحلة 0.4) على كل نقاط الـ API المحمية، لكل الأدوار الثمانية، دون قائمة يدوية:
///  - كل دور لا يملك صلاحية نقطة يُرفض بـ 403، قراءةً أو كتابة (التفويض يسبق قراءة الطلب، فالمحاولة لا تنفّذ شيئاً).
///  - كل قراءة قائمة يملكها الدور تستجيب، وكل ما تعيده داخل نطاقه: المندوب بياناته، والمشرف فريقه، ومدير الفرع
///    فرعه، والكل شركته. يُفحص كل كائن في الرد يحمل repId أو teamId أو branchId أو companyId.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class AuthorizationSweepTests(SmartRepApiFactory factory)
{
    private sealed record Actor(string UserName, UserInfo User, HttpClient Client)
    {
        public HashSet<string> Permissions { get; } = [.. User.Permissions];
    }

    private async Task<IReadOnlyList<Actor>> ActorsAsync()
    {
        var actors = new List<Actor>();
        foreach (var user in PermissionCoverageTests.DemoUserOfRole.Values)
        {
            var client = factory.CreateClient();
            var login = await SmartRepApiFactory.LoginAsync(client, user, SmartRepApiFactory.Password, "android", $"sweep-{user}");
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
            actors.Add(new Actor(user, login.User, client));
        }

        return actors;
    }

    [Fact]
    public async Task EveryProtectedEndpoint_RejectsEveryRoleWithoutItsPermission()
    {
        var ct = TestContext.Current.CancellationToken;
        var endpoints = ApiEndpointCatalog.Read(factory).Where(e => e.Protection == EndpointProtection.Permission).ToList();
        var failures = new List<string>();
        var checks = 0;

        foreach (var actor in await ActorsAsync())
        {
            foreach (var endpoint in endpoints.Where(e => !e.AllowsPermissions(actor.Permissions)))
            {
                using var request = new HttpRequestMessage(new HttpMethod(endpoint.Method), endpoint.SampleUrl());
                if (endpoint.Method is "POST" or "PUT" or "PATCH")
                {
                    // المحتوى الذي تعلنه النقطة، فيصل الطلب إلى التفويض نفسه (نقاط الملفات يرفض التوجيه غيرها بـ 415)
                    request.Content = endpoint.AcceptsMultipart ? new MultipartFormDataContent() : JsonContent.Create(new { });
                }

                using var response = await actor.Client.SendAsync(request, ct);
                checks++;
                if (response.StatusCode != HttpStatusCode.Forbidden)
                {
                    failures.Add($"{actor.UserName}: {endpoint.Key} → {(int)response.StatusCode} (المتوقع 403)");
                }
            }
        }

        checks.ShouldBeGreaterThan(1000);
        Assert.True(failures.Count == 0, $"أدوار وصلت إلى نقاط لا تملك صلاحيتها ({failures.Count} من {checks}):\n{string.Join("\n", failures.Take(60))}");
    }

    [Fact]
    public async Task AllowedListEndpoints_Respond_AndReturnOnlyDataWithinTheUserScope()
    {
        var ct = TestContext.Current.CancellationToken;
        var lists = ApiEndpointCatalog.Read(factory)
            .Where(e => e.Protection == EndpointProtection.Permission && e.Method == "GET" && !e.HasRouteParameters)
            .ToList();
        var failures = new List<string>();
        var checks = 0;

        foreach (var actor in await ActorsAsync())
        {
            foreach (var endpoint in lists.Where(e => e.AllowsPermissions(actor.Permissions)))
            {
                using var response = await actor.Client.GetAsync(endpoint.SampleUrl(), ct);
                checks++;
                var status = (int)response.StatusCode;
                if (status is 401 or 403 || status >= 500)
                {
                    failures.Add($"{actor.UserName}: {endpoint.Key} → {status} رغم امتلاكه الصلاحية");
                    continue;
                }

                if (response.StatusCode != HttpStatusCode.OK || response.Content.Headers.ContentType?.MediaType != "application/json")
                {
                    continue;
                }

                using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                failures.AddRange(ScopeViolations(actor, json.RootElement).Distinct().Take(3).Select(v => $"{actor.UserName}: {endpoint.Key} {v}"));
            }
        }

        checks.ShouldBeGreaterThan(100);
        Assert.True(failures.Count == 0, $"قوائم لا تستجيب أو تعيد بيانات خارج نطاق المستخدم ({failures.Count}، من {checks} طلباً):\n{string.Join("\n", failures.Take(60))}");
    }

    /// <summary>كل معرّف نطاق في الرد يجب أن يطابق نطاق المستخدم بحسب مستواه.</summary>
    private static IEnumerable<string> ScopeViolations(Actor actor, JsonElement element)
    {
        var level = actor.User.ScopeLevel;
        var expected = new Dictionary<string, Guid?>(StringComparer.OrdinalIgnoreCase);
        if (level is "Company" or "Branch" or "Warehouse" or "Team" or "Own")
        {
            expected["companyId"] = actor.User.CompanyId;
        }

        if (level is "Branch" or "Warehouse" or "Team" or "Own")
        {
            expected["branchId"] = actor.User.BranchId;
        }

        if (level is "Team" or "Own")
        {
            expected["teamId"] = actor.User.TeamId;
        }

        if (level is "Own")
        {
            expected["repId"] = actor.User.Id;
        }

        return expected.Count == 0 ? [] : Walk(element, expected);
    }

    private static IEnumerable<string> Walk(JsonElement element, Dictionary<string, Guid?> expected)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var property in element.EnumerateObject())
                {
                    if (expected.TryGetValue(property.Name, out var own)
                        && property.Value.ValueKind == JsonValueKind.String
                        && Guid.TryParse(property.Value.GetString(), out var value)
                        && value != own)
                    {
                        yield return $"{property.Name}={value} خارج النطاق (المتوقع {own})";
                    }

                    foreach (var violation in Walk(property.Value, expected))
                    {
                        yield return violation;
                    }
                }

                break;
            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                {
                    foreach (var violation in Walk(item, expected))
                    {
                        yield return violation;
                    }
                }

                break;
        }
    }
}
