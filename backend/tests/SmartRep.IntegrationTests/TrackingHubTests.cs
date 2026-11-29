using System.Net.Http.Json;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using SmartRep.IntegrationTests.Infrastructure;

namespace SmartRep.IntegrationTests;

/// <summary>
/// خريطة الفريق اللحظية (FR-22): مدير المبيعات المتصل بمركز التتبع يستقبل موقع المندوب لحظة بدء رحلته،
/// والمندوب نفسه (بلا صلاحية متابعة الفريق) يُرفض اتصاله.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class TrackingHubTests(SmartRepApiFactory factory)
{
    private sealed record Position(Guid RepId, string RepName, double Latitude, double Longitude, string State);

    private HubConnection Connect(string accessToken) =>
        new HubConnectionBuilder()
            .WithUrl(new Uri(factory.Server.BaseAddress, "/hubs/tracking"), options =>
            {
                options.HttpMessageHandlerFactory = _ => factory.Server.CreateHandler();
                options.Transports = HttpTransportType.LongPolling;
                options.AccessTokenProvider = () => Task.FromResult<string?>(accessToken);
            })
            .Build();

    [Fact]
    public async Task Manager_ReceivesRepPosition_Live()
    {
        var ct = TestContext.Current.CancellationToken;
        var managerLogin = await SmartRepApiFactory.LoginAsync(factory.CreateClient(), "salesmgr", SmartRepApiFactory.Password, "android", "trk-mgr");
        var repClient = factory.CreateClient();
        var repLogin = await SmartRepApiFactory.LoginAsync(repClient, "rep4", SmartRepApiFactory.Password, "android", "trk-rep");
        repClient.DefaultRequestHeaders.Authorization = new("Bearer", repLogin.AccessToken);

        var received = new TaskCompletionSource<Position>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var hub = Connect(managerLogin.AccessToken);
        hub.On<Position>("Position", p => received.TrySetResult(p));
        await hub.StartAsync(ct);

        (await repClient.PostAsJsonAsync("/api/v1/field/me/trip/start",
            new { position = new { latitude = 15.33, longitude = 44.20, accuracyMeters = 9.0, isMocked = false } }, ct)).EnsureSuccessStatusCode();

        var position = await received.Task.WaitAsync(TimeSpan.FromSeconds(10), ct);
        position.RepName.ShouldBe("ياسر المقطري");
        position.Latitude.ShouldBe(15.33, 0.0001);

        (await repClient.PostAsJsonAsync("/api/v1/field/me/trip/close", new { position = (object?)null }, ct)).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task Rep_CannotSubscribeToTeamTracking()
    {
        var ct = TestContext.Current.CancellationToken;
        var repLogin = await SmartRepApiFactory.LoginAsync(factory.CreateClient(), "rep2", SmartRepApiFactory.Password, "android", "trk-rep2");

        await using var hub = Connect(repLogin.AccessToken);
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        hub.Closed += _ =>
        {
            closed.TrySetResult();
            return Task.CompletedTask;
        };

        try
        {
            await hub.StartAsync(ct);
        }
        catch (Exception)
        {
            closed.TrySetResult();
        }

        await closed.Task.WaitAsync(TimeSpan.FromSeconds(10), ct);
        hub.State.ShouldBe(HubConnectionState.Disconnected);
    }
}
