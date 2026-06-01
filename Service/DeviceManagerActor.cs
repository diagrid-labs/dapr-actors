using Dapr.Actors;
using Dapr.Actors.Runtime;

namespace SmartDevice.Service;

internal class DeviceManagerActor(ActorHost host) : Actor(host), IDeviceManagerActor, IRemindable
{
    public static readonly TimeSpan DefaultAlarmDuration = TimeSpan.FromSeconds(5);
    public const string Name = "device-manager";
    public static readonly ActorId SingletonId = new(Name);
    private const string DeviceIdsKey = "device-ids";
    private const string ClearAlarmsKey = "clear-alarms";

    // note: Some actor lifecycle methods that can be overridden.
    // protected override Task OnActivateAsync() => Task.CompletedTask;
    // protected override Task OnDeactivateAsync() => Task.CompletedTask;
    // protected override Task OnPostActorMethodAsync(ActorMethodContext actorMethodContext) => Task.CompletedTask;
    // protected override Task OnActorMethodFailedAsync(ActorMethodContext actorMethodContext, Exception e) => Task.CompletedTask;

    protected override async Task OnPreActorMethodAsync(ActorMethodContext actorMethodContext)
    {
        // note: This prevents stale state between actor method invocations.
        await StateManager.ClearCacheAsync();
    }

    public async Task ReceiveReminderAsync(string reminderName, byte[] state, TimeSpan dueTime, TimeSpan period)
    {
        if (reminderName.StartsWith("clear-alarms")) await ClearAlarmForAllDetectors();
    }
    
    public async Task<ISmokeDetectorActor> RegisterDeviceAsync(string deviceId, string location)
    {
        var deviceIds = await ListDeviceIds();
        
        if (deviceIds.Contains(deviceId)) throw new ArgumentException($"Device with ID {deviceId} is already registered.");

        var newSmokeDetector = ProxyFactory.CreateActorProxy<ISmokeDetectorActor>(new(deviceId), SmokeDetectorActor.Name);
        
        // note: We need to provide the new device with its location.
        await newSmokeDetector.Initialize(location);

        deviceIds = deviceIds.Append(deviceId).Distinct().ToArray();

        await StateManager.SetStateAsync(DeviceIdsKey, deviceIds);

        return newSmokeDetector;
    }

    public async Task<string[]> ListDeviceIds()
    {
        return await StateManager.TryGetStateAsync<string[]>(DeviceIdsKey) switch
        {
            { HasValue: true } hasValue => hasValue.Value,
            _ => [],
        };
    }

    public async Task TriggerAlarmForAllDetectors()
    {
        var deviceIds = await ListDeviceIds();

        foreach (var deviceId in deviceIds)
        {
            var proxySmartDevice = ProxyFactory.CreateActorProxy<ISmokeDetectorActor>(new(deviceId), SmokeDetectorActor.Name);

            await proxySmartDevice.SoundAlarm();
        }
        
        await RegisterReminderAsync(ClearAlarmsKey, null, DefaultAlarmDuration, TimeSpan.FromMilliseconds(-1));
    }

    public async Task ClearAlarmForAllDetectors()
    {
        var clearAlarmsReminder = await GetReminderAsync(ClearAlarmsKey);

        if (clearAlarmsReminder is not null) await UnregisterReminderAsync(clearAlarmsReminder);
        
        var deviceIds = await ListDeviceIds();

        foreach (var deviceId in deviceIds)
        {
            var proxySmartDevice = ProxyFactory.CreateActorProxy<ISmokeDetectorActor>(new(deviceId), SmokeDetectorActor.Name);

            await proxySmartDevice.ClearAlarm();
        }
    }
}
