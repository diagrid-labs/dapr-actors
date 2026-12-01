using Scalar.AspNetCore;
using ServiceDefaults;
using SmartDevice.Service;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

builder.Services.AddOpenApi();

builder.Services
    .AddSignalR()
    .AddStackExchangeRedis(builder.Configuration.GetConnectionString("cache") ?? throw new("Missing cache connection string"))
;

// The browser UI is served from a different origin (the Vite dev server), so it needs CORS.
// SignalR negotiation sends credentials, which requires an explicit origin list (not AllowAnyOrigin).

var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
    ?? [
        "http://localhost:5173", 
        "http://127.0.0.1:5173", 
        "http://dapr-actors.localhost:8080",
    ];

builder.Services.AddCors(options =>
{
    options.AddPolicy("ui", policy => policy
        .WithOrigins(allowedOrigins)
        .AllowAnyHeader()
        .AllowAnyMethod()
        .AllowCredentials());
});

builder.Services.AddActors(options =>
{
    // Register actor types and configure actor settings
    // Register under the same type names the proxies target (DeviceManagerActor.Name etc.);
    // without this they'd register under the class names and actor calls wouldn't route.
    options.Actors.RegisterActor<DeviceManagerActor>(DeviceManagerActor.Name);
    options.Actors.RegisterActor<SmokeDetectorActor>(SmokeDetectorActor.Name);
    options.ReentrancyConfig = new()
    {
        Enabled = true,
        MaxStackDepth = 32,
    };
});

var app = builder.Build();

app.UseCors("ui");
app.MapDefaultEndpoints();
app.MapOpenApi();
app.MapScalarApiReference();
app.MapActorsHandlers();
app.MapHub<DeviceManagerHub>("device-manager");
app.MapDeviceManagerEndpoints();

app.Run();
