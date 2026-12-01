using Aspire.Hosting.Yarp;
using CommunityToolkit.Aspire.Hosting.Dapr;

var builder = DistributedApplication.CreateBuilder(args);

var password = builder.AddParameter("password", "zxczxc123", true);

// note: The image tags below are pinned to exact versions and are bumped by hand,
// because Dependabot can't see tags in C# code.
var cache = builder
    .AddValkey("cache", 6379, password)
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
    .WithArgs("task", "--cwd", "/app", "dev", "--host", "0.0.0.0", "--port", "5173")
    .WithHttpEndpoint(targetPort: 5173, name: "http")
    .WithEnvironment("VITE_SERVICE_URL", "http://api.dapr-actors.localhost")
    .WaitFor(service)
;

builder
    .AddYarp("proxy")
    .WithImageTag("2.3.0-preview.5")
    .WithContainerName("dapr-actors-proxy")
    .WaitFor(ui)
    .WithHostPort(80)
    .WithConfiguration((yarpConfiguration) =>
    {
        yarpConfiguration.AddRoute(service.GetEndpoint("http")).WithMatchHosts("api.dapr-actors.localhost");
        yarpConfiguration.AddRoute(ui.GetEndpoint("http")).WithMatchHosts("dapr-actors.localhost");
    })
;

builder.Build().Run();
