using Dapr.Actors;

namespace SmartDevice.Service;

public interface ISmokeDetectorActor : IActor
{
    Task<SmokeDetectorData> GetData();
    Task Initialize(string location);
    Task SmokeDetected();
    Task SoundAlarm();
    Task ClearAlarm();
}

public record SmokeDetectorData
{   
    public required string Location { get; init; }
    public required string Status { get; set; }

    public override string ToString()
    {
        return $"Location: {Location}, Status: {Status}";
    }
}
