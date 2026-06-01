using Dapr.Actors.Client;

using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using SmartDevice.Service.WireType;

namespace SmartDevice.Service;

public static class DeviceManagerEndpointExtensions
{
    public static void MapDeviceManagerEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("device-manager");

        group.MapPost("device", AddDevice);
        group.MapPost("{deviceId}/trigger", TriggerDevice);
        group.MapPost("{deviceId}/clear", ClearDevice);
        group.MapPost("trigger", TriggerAll);
        group.MapPost("clear", ClearAll);
    }

    public static async Task<NoContent> ClearDevice(
        [FromServices] IActorProxyFactory actors,
        string deviceId
    )
    {
        var detector = actors.CreateActorProxy<ISmokeDetectorActor>(new(deviceId), SmokeDetectorActor.Name);

        await detector.ClearAlarm();

        return TypedResults.NoContent();
    }

    public static async Task<NoContent> ClearAll([FromServices] IActorProxyFactory actors)
    {
        var manager = actors.CreateActorProxy<IDeviceManagerActor>(DeviceManagerActor.SingletonId, DeviceManagerActor.Name);

        await manager.ClearAlarmForAllDetectors();

        return TypedResults.NoContent();
    }

    public static async Task<NoContent> TriggerDevice(
        [FromServices] IActorProxyFactory actors,
        string deviceId
    )
    {
        var detector = actors.CreateActorProxy<ISmokeDetectorActor>(new(deviceId), SmokeDetectorActor.Name);

        // Simulate this detector sensing smoke; it cascades through the controller to alarm every device.
        await detector.SmokeDetected();

        return TypedResults.NoContent();
    }

    public static async Task<NoContent> TriggerAll([FromServices] IActorProxyFactory actors)
    {
        var manager = actors.CreateActorProxy<IDeviceManagerActor>(DeviceManagerActor.SingletonId, DeviceManagerActor.Name);

        await manager.TriggerAlarmForAllDetectors();

        return TypedResults.NoContent();
    }

    public static async Task<Ok<SmokeDetectorStatus>> AddDevice(
        [FromServices] IActorProxyFactory actors,
        [FromBody] AddDeviceRequest request
    )
    {
        var manager = actors.CreateActorProxy<IDeviceManagerActor>(DeviceManagerActor.SingletonId, DeviceManagerActor.Name);

        var newDetector = await manager.RegisterDeviceAsync(request.Id, request.Location);
        var newDetectorData = await newDetector.GetData();
        
        return TypedResults.Ok(new SmokeDetectorStatus
        {
            Id = request.Id,
            Location = newDetectorData.Location,
            Status = newDetectorData.Status,
        });
    }
}

public record AddDeviceRequest
{
    public required string Id { get; init; }
    public required string Location { get; init; }
}