using Aspire.Hosting.Yarp;
using CommunityToolkit.Aspire.Hosting.Dapr;

var builder = DistributedApplication.CreateBuilder(args);

var password = builder.AddParameter("password", "zxczxc123", true);

var cache = builder
    .AddValkey("cache", 6379, password)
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

var ui = builder.AddContainer("ui", "ghcr.io/denoland/deno", "latest")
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
