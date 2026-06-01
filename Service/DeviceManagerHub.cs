using Dapr.Actors.Client;

using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using SmartDevice.Service.WireType;

namespace SmartDevice.Service;

public class DeviceManagerHub : Hub
{
    public const string Group = "device-manager";
    
    public const string DetectorStatusUpdateMethod = "detector-status-update";
    
    [HubMethodName("join-device-manager")]
    public async Task<DeviceManagerStatus> JoinDeviceManager([FromServices] IActorProxyFactory actors)
    {
        var manager = actors.CreateActorProxy<IDeviceManagerActor>(DeviceManagerActor.SingletonId, DeviceManagerActor.Name);

        var registeredDeviceIds = await manager.ListDeviceIds();

        // note: Safe to join the group now.
        await Groups.AddToGroupAsync(Context.ConnectionId, Group);

        return new()
        {
            SmokeDetectors = await registeredDeviceIds.ToAsyncEnumerable().Select(async (deviceId, _, _) =>
            {
                var detector = actors.CreateActorProxy<ISmokeDetectorActor>(new(deviceId), SmokeDetectorActor.Name);
                var detectorData = await detector.GetData();
                
                return new SmokeDetectorStatus
                {
                    Id = deviceId,
                    Location = detectorData.Location,
                    Status = detectorData.Status,
                };
            }).ToListAsync(),
        };
    }
    
    [HubMethodName("leave-device-manager")]
    public async Task LeaveDeviceManager()
    {
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, Group);
    }
}