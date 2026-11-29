using System.Net;
using System.Net.Http.Json;
using SmartRep.IntegrationTests.Infrastructure;

namespace SmartRep.IntegrationTests;

/// <summary>
/// التتبع الميداني (الدورة S3): لا عملية خارج رحلة مفتوحة (BR-10)، والتحقق الجغرافي واستثناؤه بسبب (BR-11)،
/// والمسافة من النقاط (BR-12)، وتنبيه المشرف، ومنع إقفال الرحلة وفيها زيارة مفتوحة.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class FieldTests(SmartRepApiFactory factory)
{
    private sealed record Customer(Guid Id, string Name, double? Latitude, double? Longitude, int GeofenceMeters);

    private sealed record Trip(Guid Id, double DistanceKm, int Visits, string Status, int Exceptions);

    private sealed record Day(Trip? Trip, List<Customer> Customers);

    private sealed record Alert(string Type, Guid RepId);

    private sealed record Page<T>(List<T> Items);

    private sealed record RepLive(Guid RepId, string Name, string State, int VisitsDone);

    private sealed record Live(List<RepLive> Reps);

    [Fact]
    public async Task FieldDay_GeofenceAndTripRules()
    {
        var ct = TestContext.Current.CancellationToken;
        var rep = await factory.CreateClientForAsync("rep1");
        var supervisor = await factory.CreateClientForAsync("sup1");

        var day = await rep.GetFromJsonAsync<Day>("/api/v1/field/me/day", ct);
        var customer = day!.Customers.First(c => c.Latitude.HasValue);
        var at = new { latitude = customer.Latitude!.Value, longitude = customer.Longitude!.Value, accuracyMeters = 10.0, isMocked = false };

        // BR-10: لا زيارة قبل بدء الرحلة
        (await rep.PostAsJsonAsync("/api/v1/field/me/visits", new { customerId = customer.Id, position = at }, ct))
            .StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);

        (await rep.PostAsJsonAsync("/api/v1/field/me/trip/start", new { position = new { latitude = 15.3547, longitude = 44.2066, accuracyMeters = 8.0, isMocked = false } }, ct))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
        (await rep.PostAsJsonAsync("/api/v1/field/me/trip/start", new { position = (object?)null }, ct)).StatusCode.ShouldBe(HttpStatusCode.Conflict);

        // نقطتان متتاليتان: المسافة تُحسب من النقاط فقط
        var now = DateTime.UtcNow;
        (await rep.PostAsJsonAsync("/api/v1/field/me/trip/points", new
        {
            points = new[]
            {
                new { latitude = 15.3600, longitude = 44.2066, accuracyMeters = 10.0, speedKmh = 30.0, isMocked = false, recordedAtUtc = now.AddSeconds(15) },
                new { latitude = 15.3700, longitude = 44.2066, accuracyMeters = 10.0, speedKmh = 30.0, isMocked = false, recordedAtUtc = now.AddSeconds(45) },
            },
        }, ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

        // BR-11: خارج النطاق بلا سبب مرفوض، وبسبب يُقبل ويُعلَّم استثناءً
        var far = new { latitude = customer.Latitude.Value + 0.01, longitude = customer.Longitude.Value, accuracyMeters = 10.0, isMocked = false };
        (await rep.PostAsJsonAsync("/api/v1/field/me/visits", new { customerId = customer.Id, position = far }, ct))
            .StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        var visit = await rep.PostAsJsonAsync("/api/v1/field/me/visits", new { customerId = customer.Id, position = far, exceptionReason = "الطريق مغلق" }, ct);
        visit.StatusCode.ShouldBe(HttpStatusCode.OK);
        var visitId = await visit.Content.ReadFromJsonAsync<Guid>(ct);

        // لا إقفال للرحلة وفيها زيارة مفتوحة
        (await rep.PostAsJsonAsync("/api/v1/field/me/trip/close", new { position = (object?)null }, ct)).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);

        // المشرف يرى المندوب «في زيارة» وتنبيه خارج النطاق
        var live = await supervisor.GetFromJsonAsync<Live>("/api/v1/field/live", ct);
        live!.Reps.First(r => r.Name == "أحمد الشامي").State.ShouldBe("InVisit");
        var alerts = await supervisor.GetFromJsonAsync<Page<Alert>>("/api/v1/field/alerts?unacknowledged=true", ct);
        alerts!.Items.ShouldContain(a => a.Type == "OutsideGeofence");

        (await rep.PostAsJsonAsync($"/api/v1/field/me/visits/{visitId}/checkout", new { outcome = "NoOrder" }, ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await rep.PostAsJsonAsync("/api/v1/field/me/trip/close", new { position = (object?)null }, ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var after = await rep.GetFromJsonAsync<Day>("/api/v1/field/me/day", ct);
        after!.Trip!.Status.ShouldBe("Closed");
        after.Trip.Visits.ShouldBe(1);
        after.Trip.Exceptions.ShouldBe(1);
        after.Trip.DistanceKm.ShouldBeGreaterThan(1.5);

        // المندوب لا يصل لخريطة الفريق
        (await rep.GetAsync("/api/v1/field/live", ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }
}
