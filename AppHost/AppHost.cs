using AppHost;
using Aspire.Hosting.Lifecycle;
using Aspire.Hosting.Yarp;
using CommunityToolkit.Aspire.Hosting.Dapr;
using Microsoft.Extensions.DependencyInjection;

var builder = DistributedApplication.CreateBuilder(args);

builder.AddDapr();

builder.Services.AddEventingSubscriber<FlowDaprSidecarAnnotations>();

var password = builder.AddParameter("password", "zxczxc123", true);

// note: The image tags below are pinned to exact versions and are bumped by hand,
// because Dependabot can't see tags in C# code.
// note: Port 6380, not 6379: `dapr init` already runs dapr_redis on 6379.
// Resources/dapr/state.yaml points at this port.
var cache = builder
    .AddValkey("cache", 6380, password)
    .WithImageTag("9.1.2")
    .WithContainerName("dapr-actors-cache")
;

var service = builder
    .AddProject<Projects.Service>("service")
    .WithReference(cache)
    .WaitFor(cache)
    .WithDaprSidecar(new DaprSidecarOptions
    {
        ResourcesPaths = 
        [
            "Resources/dapr/",
        ],
    })
;

// note: Bumped by hand, see the note above the cache.
var ui = builder.AddContainer("ui", "ghcr.io/denoland/deno", "2.9.8")
    .WithContainerName("dapr-actors-ui")
    .WithReference(service)
    .WithBindMount("../ui", "/app")
    // note: The bind-mounted ui folder has no node_modules on a fresh checkout, so install first.
    .WithEntrypoint("sh")
    .WithArgs("-c", "cd /app && deno install --frozen && deno task dev --host 0.0.0.0 --port 5173")
    .WithHttpEndpoint(targetPort: 5173, name: "http")
    .WithEnvironment("VITE_SERVICE_URL", "http://api.dapr-actors.localhost:8080")
    .WaitFor(service)
;

builder
    .AddYarp("proxy")
    .WithImageTag("2.3.0-preview.5")
    .WithContainerName("dapr-actors-proxy")
    .WaitFor(ui)
    .WithHostPort(8080)
    .WithConfiguration((yarpConfiguration) =>
    {
        yarpConfiguration.AddRoute(service.GetEndpoint("http")).WithMatchHosts("api.dapr-actors.localhost");
        yarpConfiguration.AddRoute(ui.GetEndpoint("http")).WithMatchHosts("dapr-actors.localhost");
    })
;

builder.Build().Run();
