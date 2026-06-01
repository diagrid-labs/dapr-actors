using Dapr.Actors.Runtime;
using Microsoft.AspNetCore.SignalR;
using SmartDevice.Service.WireType;

namespace SmartDevice.Service;

internal class SmokeDetectorActor(
    ActorHost host,
    // note: Standard ASP.NET Core dependency injection is available in Dapr Actors
    IHubContext<DeviceManagerHub> hub
) : Actor(host), ISmokeDetectorActor
{
    public const string Name = "smoke-detector";
    private const string DeviceDataKey = "device-data";

    // note: Some actor lifecycle methods that can be overridden.
    // protected override async Task OnActivateAsync() => Task.CompletedTask;
    // protected override Task OnDeactivateAsync() => Task.CompletedTask;
    // protected override Task OnPostActorMethodAsync(ActorMethodContext actorMethodContext) => Task.CompletedTask;
    // protected override Task OnActorMethodFailedAsync(ActorMethodContext actorMethodContext, Exception e) => Task.CompletedTask;

    protected override async Task OnPreActorMethodAsync(ActorMethodContext actorMethodContext)
    {
        // note: This prevents stale state between actor method invocations.
        await StateManager.ClearCacheAsync();
    }

    public async Task Initialize(string location)
    {
        await SetData(new()
        {
            Status = "ready",
            Location = location,
        });
    }
    
    public async Task SmokeDetected()
    {
        var managerProxy = ProxyFactory.CreateActorProxy<IDeviceManagerActor>(DeviceManagerActor.SingletonId, DeviceManagerActor.Name);

        await managerProxy.TriggerAlarmForAllDetectors();
    }

    public async Task SoundAlarm()
    {
        var data = await GetData();
        
        data.Status = "alarm";
        
        await SetData(data);
        await BroadcastUpdate(data);
    }

    public async Task ClearAlarm()
    {
        var data = await GetData();
        
        data.Status = "ready";

        await SetData(data);
        await BroadcastUpdate(data);
    }

    // note: Internal utility method to broadcast updates.
    private async Task BroadcastUpdate(SmokeDetectorData data)
    {
        await hub.Clients
            .Group(DeviceManagerHub.Group)
            .SendAsync(DeviceManagerHub.DetectorStatusUpdateMethod, new SmokeDetectorStatus
            {
                Id = Id.GetId(),
                Location = data.Location,
                Status = data.Status,
            })
        ;
    }

    public async Task<SmokeDetectorData> GetData()
    {
        return await StateManager.GetStateAsync<SmokeDetectorData>(DeviceDataKey);
    }
    
    private async Task SetData(SmokeDetectorData data)
    {
        await StateManager.SetStateAsync(DeviceDataKey, data);
    }
}
