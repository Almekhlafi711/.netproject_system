using System.Net.Http.Json;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using SmartRep.IntegrationTests.Infrastructure;

namespace SmartRep.IntegrationTests;

/// <summary>
/// الاتصال اللحظي (SignalR): الرسالة تصل للمستلم فوراً عبر WebSocket دون أن يطلبها،
/// وإشعار القراءة يصل للمرسل، والاتصال بلا توكن مرفوض.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class RealtimeTests(SmartRepApiFactory factory)
{
    private sealed record Contact(Guid UserId, string FullName);

    private sealed record PushedMessage(Guid Id, Guid ConversationId, Guid SenderId, string Body, string Priority);

    private HubConnection Connect(string accessToken) =>
        new HubConnectionBuilder()
            .WithUrl(new Uri(factory.Server.BaseAddress, "/hubs/notifications"), options =>
            {
                // الاتصال عبر خادم الاختبار في الذاكرة (لا شبكة حقيقية)
                options.HttpMessageHandlerFactory = _ => factory.Server.CreateHandler();
                options.Transports = HttpTransportType.LongPolling;
                options.AccessTokenProvider = () => Task.FromResult<string?>(accessToken);
            })
            .Build();

    [Fact]
    public async Task MessageAndReadReceipt_ArePushedInstantly()
    {
        var ct = TestContext.Current.CancellationToken;
        var gmClient = factory.CreateClient();
        var gmLogin = await SmartRepApiFactory.LoginAsync(gmClient, "gm", SmartRepApiFactory.Password, "android", "rt-gm");
        var financeClient = factory.CreateClient();
        var financeLogin = await SmartRepApiFactory.LoginAsync(financeClient, "finance", SmartRepApiFactory.Password, "android", "rt-fin");
        gmClient.DefaultRequestHeaders.Authorization = new("Bearer", gmLogin.AccessToken);
        financeClient.DefaultRequestHeaders.Authorization = new("Bearer", financeLogin.AccessToken);

        // المالي متصل وينتظر
        var received = new TaskCompletionSource<PushedMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var financeHub = Connect(financeLogin.AccessToken);
        financeHub.On<PushedMessage>("MessagePosted", m => received.TrySetResult(m));
        await financeHub.StartAsync(ct);

        // والمدير العام متصل لينتظر إشعار القراءة
        var readReceipt = new TaskCompletionSource<Guid>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var gmHub = Connect(gmLogin.AccessToken);
        gmHub.On<Guid, Guid, DateTime>("ConversationRead", (conversationId, _, _) => readReceipt.TrySetResult(conversationId));
        await gmHub.StartAsync(ct);

        // المدير العام يرسل عبر HTTP العادي
        var contacts = await gmClient.GetFromJsonAsync<List<Contact>>("/api/v1/notify/contacts", ct);
        var financeId = contacts!.Single(c => c.FullName.Contains("المالي", StringComparison.Ordinal)).UserId;
        var body = $"رسالة لحظية {Guid.NewGuid():N}";
        (await gmClient.PostAsJsonAsync("/api/v1/notify/messages", new { recipientId = financeId, body, priority = "Urgent" }, ct)).EnsureSuccessStatusCode();

        // تصل للمالي دون أن يطلبها
        var pushed = await received.Task.WaitAsync(TimeSpan.FromSeconds(10), ct);
        pushed.Body.ShouldBe(body);
        pushed.Priority.ShouldBe("Urgent");

        // المالي يقرأ ← إشعار القراءة يصل للمدير العام لحظياً
        (await financeClient.PostAsync($"/api/v1/notify/conversations/{pushed.ConversationId}/read", null, ct)).EnsureSuccessStatusCode();
        (await readReceipt.Task.WaitAsync(TimeSpan.FromSeconds(10), ct)).ShouldBe(pushed.ConversationId);
    }

    [Fact]
    public async Task Hub_RejectsAnonymousConnection()
    {
        await using var hub = Connect(accessToken: string.Empty);
        await Should.ThrowAsync<HttpRequestException>(() => hub.StartAsync(TestContext.Current.CancellationToken));
    }
}
