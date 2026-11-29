using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using SmartRep.IntegrationTests.Infrastructure;

namespace SmartRep.IntegrationTests;

/// <summary>المراسلات (FR-39): الإرسال، عدّاد غير المقروء، إشعار القراءة، ونطاق الإعلانات.</summary>
[Collection(ApiCollection.Name)]
public sealed class MessagingTests(SmartRepApiFactory factory)
{
    private sealed record Contact(Guid UserId, string FullName, Guid? ConversationId, int UnreadCount, string? LastMessagePreview);

    private sealed record Message(Guid Id, Guid ConversationId, string Body, bool IsMine, bool IsRead, string Priority);

    private sealed record MessagesPage(Guid ConversationId, IReadOnlyList<Message> Items, bool HasMore);

    private sealed record Broadcast(Guid ConversationId, string Subject, int RecipientsCount);

    [Fact]
    public async Task DirectMessage_UnreadCount_And_ReadReceipt()
    {
        var ct = TestContext.Current.CancellationToken;
        var gm = await factory.CreateClientForAsync("gm");
        var finance = await factory.CreateClientForAsync("finance");

        var financeId = (await gm.GetFromJsonAsync<List<Contact>>("/api/v1/notify/contacts", ct))!
            .Single(c => c.FullName.Contains("المالي", StringComparison.Ordinal)).UserId;

        // المدير العام يرسل رسالة عاجلة
        var sent = await gm.PostAsJsonAsync("/api/v1/notify/messages", new { recipientId = financeId, body = "راجع ذمم فرع عدن اليوم", priority = "Urgent" }, ct);
        sent.EnsureSuccessStatusCode();
        var message = (await sent.Content.ReadFromJsonAsync<Message>(ct))!;
        message.Priority.ShouldBe("Urgent");

        // المستلم يرى رسالة غير مقروءة
        (await finance.GetFromJsonAsync<int>("/api/v1/notify/unread-count", ct)).ShouldBeGreaterThanOrEqualTo(1);

        // يقرأ المحادثة
        var page = await finance.GetFromJsonAsync<MessagesPage>($"/api/v1/notify/conversations/{message.ConversationId}/messages", ct);
        page!.Items.ShouldContain(m => m.Body == "راجع ذمم فرع عدن اليوم" && !m.IsMine);
        (await finance.PostAsync($"/api/v1/notify/conversations/{message.ConversationId}/read", null, ct)).EnsureSuccessStatusCode();

        // المرسل يرى علامة القراءة
        var senderView = await gm.GetFromJsonAsync<MessagesPage>($"/api/v1/notify/conversations/{message.ConversationId}/messages", ct);
        senderView!.Items.Single(m => m.Id == message.Id).IsRead.ShouldBeTrue();

        // الأوقات القادمة من القاعدة تُعاد بعلامة UTC (Z)، وإلا يعرضها المتصفح بتوقيت خاطئ
        var raw = await gm.GetFromJsonAsync<JsonElement>($"/api/v1/notify/conversations/{message.ConversationId}/messages", ct);
        raw.GetProperty("items")[0].GetProperty("sentAtUtc").GetString()!.ShouldEndWith("Z");
    }

    [Fact]
    public async Task OutsiderCannotReadConversation()
    {
        var ct = TestContext.Current.CancellationToken;
        var gm = await factory.CreateClientForAsync("gm");
        var finance = await factory.CreateClientForAsync("finance");
        var itAdmin = await factory.CreateClientForAsync("itadmin");

        var financeId = (await gm.GetFromJsonAsync<List<Contact>>("/api/v1/notify/contacts", ct))!
            .Single(c => c.FullName.Contains("المالي", StringComparison.Ordinal)).UserId;
        var sent = await gm.PostAsJsonAsync("/api/v1/notify/messages", new { recipientId = financeId, body = "سري" }, ct);
        var conversationId = (await sent.Content.ReadFromJsonAsync<Message>(ct))!.ConversationId;

        // طرف ثالث لا يعرف حتى أن المحادثة موجودة
        var response = await itAdmin.GetAsync($"/api/v1/notify/conversations/{conversationId}/messages", ct);
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        _ = finance;
    }

    [Fact]
    public async Task Broadcast_RespectsSenderScope()
    {
        var ct = TestContext.Current.CancellationToken;

        // مدير المبيعات (نطاق الفرع) لا يستطيع مخاطبة الشركة كلها
        var salesManager = await factory.CreateClientForAsync("salesmgr");
        var denied = await salesManager.PostAsJsonAsync("/api/v1/notify/broadcasts",
            new { subject = "تعميم", body = "نص", priority = "Normal", audience = "Company" }, ct);
        denied.StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        // المدير العام (نطاق الشركة) يستطيع، ويصل الإعلان للمستلمين
        var gm = await factory.CreateClientForAsync("gm");
        var created = await gm.PostAsJsonAsync("/api/v1/notify/broadcasts",
            new { subject = "اجتماع الأحد", body = "اجتماع عام الساعة 9 صباحاً", priority = "High", audience = "Company" }, ct);
        created.EnsureSuccessStatusCode();

        var received = await salesManager.GetFromJsonAsync<List<Broadcast>>("/api/v1/notify/broadcasts", ct);
        received!.ShouldContain(b => b.Subject == "اجتماع الأحد");
    }
}
