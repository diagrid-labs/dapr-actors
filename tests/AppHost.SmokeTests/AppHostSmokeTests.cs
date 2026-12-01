using System.Net;
using System.Net.Http.Json;
using Aspire.Hosting.Testing;
using Microsoft.AspNetCore.SignalR.Client;

namespace AppHost.SmokeTests;

// Starts the whole AppHost (Valkey, the Service with its Dapr sidecar, the UI and the proxy) and
// needs Docker and an initialized Dapr (dapr init --runtime-version 1.19.2). It uses the fixed
// port 6380 for Valkey (the Dapr state component points at it) and port 8080 for the proxy,
// so stop `aspire run` / `dotnet run --project AppHost` first.
public class AppHostSmokeTests
{
    private static readonly TimeSpan StartupTimeout = TimeSpan.FromMinutes(5);

    private record DetectorStatus(string Id, string Location, string Status);
    private record Snapshot(List<DetectorStatus> SmokeDetectors);

    [Fact]
    public async Task Detector_goes_into_alarm_when_triggered_and_back_to_ready_when_cleared()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        // The testing builder randomizes ports by default. The Dapr state component in
        // AppHost/Resources/dapr points at localhost:6380, so keep the fixed ports.
        var appHost = await DistributedApplicationTestingBuilder.CreateAsync<Projects.AppHost>(
            ["DcpPublisher:RandomizePorts=false"],
            cancellationToken);
        await using var app = await appHost.BuildAsync(cancellationToken);
        await app.StartAsync(cancellationToken);

        using (var startup = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
        {
            startup.CancelAfter(StartupTimeout);
            foreach (var resource in new[] { "cache", "service", "service-dapr-cli", "ui" })
                await app.ResourceNotifications.WaitForResourceHealthyAsync(resource, startup.Token);
        }

        var http = app.CreateHttpClient("service", "http");
        var deviceId = "smoke-" + Guid.NewGuid().ToString("N")[..8];

        // The actor runtime can need a moment after the sidecar is healthy, so retry the first call.
        var add = await RetryAsync(async () =>
        {
            var response = await http.PostAsJsonAsync("device-manager/device", new { id = deviceId, location = "Smoke test" }, cancellationToken);
            return response.IsSuccessStatusCode ? response : null;
        }, TimeSpan.FromSeconds(60), cancellationToken);
        Assert.NotNull(add);
        Assert.Equal("ready", (await add.Content.ReadFromJsonAsync<DetectorStatus>(cancellationToken))!.Status);

        await using var hub = new HubConnectionBuilder()
            .WithUrl(new Uri(http.BaseAddress!, "device-manager"))
            .Build();
        await hub.StartAsync(cancellationToken);

        // Same call the UI makes to read the state of every detector.
        async Task<string?> StatusAsync()
        {
            var snapshot = await hub.InvokeAsync<Snapshot>("join-device-manager", cancellationToken);
            return snapshot.SmokeDetectors.SingleOrDefault(d => d.Id == deviceId)?.Status;
        }

        var trigger = await http.PostAsync($"device-manager/{deviceId}/trigger", null, cancellationToken);
        Assert.Equal(HttpStatusCode.NoContent, trigger.StatusCode);
        // A reminder clears the alarm again after 5 seconds, so read the state straight away.
        Assert.Equal("alarm", await StatusAsync());

        var clear = await http.PostAsync($"device-manager/{deviceId}/clear", null, cancellationToken);
        Assert.Equal(HttpStatusCode.NoContent, clear.StatusCode);
        Assert.Equal("ready", await StatusAsync());
    }

    private static async Task<T?> RetryAsync<T>(Func<Task<T?>> attempt, TimeSpan timeout, CancellationToken cancellationToken) where T : class
    {
        var deadline = DateTime.UtcNow + timeout;
        while (true)
        {
            try
            {
                var result = await attempt();
                if (result is not null) return result;
            }
            catch (HttpRequestException)
            {
            }

            if (DateTime.UtcNow >= deadline) return null;
            await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
        }
    }
}
