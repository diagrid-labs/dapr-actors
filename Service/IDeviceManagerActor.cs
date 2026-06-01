using Dapr.Actors;

namespace SmartDevice.Service;

public interface IDeviceManagerActor : IActor
{
    Task<ISmokeDetectorActor> RegisterDeviceAsync(string deviceId, string location);
    Task<string[]> ListDeviceIds();
    Task TriggerAlarmForAllDetectors();
    Task ClearAlarmForAllDetectors();
}
