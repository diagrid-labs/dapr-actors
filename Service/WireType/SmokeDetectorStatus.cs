namespace SmartDevice.Service.WireType;

public record SmokeDetectorStatus
{
    public required string Id { get; init; }
    public required string Location { get; init; }
    public required string Status { get; init; }
}
