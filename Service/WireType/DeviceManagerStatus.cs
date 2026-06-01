namespace SmartDevice.Service.WireType;

public record DeviceManagerStatus
{
    public required IList<SmokeDetectorStatus> SmokeDetectors { get; init; }
}