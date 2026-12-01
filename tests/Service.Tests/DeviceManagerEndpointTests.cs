using Dapr.Actors;
using Dapr.Actors.Client;
using Microsoft.AspNetCore.Http.HttpResults;
using NSubstitute;
using SmartDevice.Service;

namespace Service.Tests;

public class DeviceManagerEndpointTests
{
    private readonly IActorProxyFactory _proxies = Substitute.For<IActorProxyFactory>();

    private ISmokeDetectorActor Detector(string id)
    {
        var detector = Substitute.For<ISmokeDetectorActor>();
        _proxies.CreateActorProxy<ISmokeDetectorActor>(
            Arg.Is<ActorId>(a => a.GetId() == id), "smoke-detector").Returns(detector);
        return detector;
    }

    private IDeviceManagerActor Manager()
    {
        var manager = Substitute.For<IDeviceManagerActor>();
        _proxies.CreateActorProxy<IDeviceManagerActor>(
            Arg.Is<ActorId>(a => a.GetId() == "device-manager"), "device-manager").Returns(manager);
        return manager;
    }

    [Fact]
    public async Task AddDevice_registers_the_detector_and_returns_its_status()
    {
        var manager = Manager();
        var detector = Substitute.For<ISmokeDetectorActor>();
        detector.GetData().Returns(new SmokeDetectorData { Location = "Kitchen", Status = "ready" });
        manager.RegisterDeviceAsync("1", "Kitchen").Returns(detector);

        var result = await DeviceManagerEndpointExtensions.AddDevice(_proxies, new AddDeviceRequest { Id = "1", Location = "Kitchen" });

        var ok = Assert.IsType<Ok<SmartDevice.Service.WireType.SmokeDetectorStatus>>(result);
        Assert.Equal("1", ok.Value!.Id);
        Assert.Equal("Kitchen", ok.Value.Location);
        Assert.Equal("ready", ok.Value.Status);
    }

    [Fact]
    public async Task TriggerDevice_tells_that_detector_it_sensed_smoke()
    {
        var detector = Detector("3");

        var result = await DeviceManagerEndpointExtensions.TriggerDevice(_proxies, "3");

        Assert.IsType<NoContent>(result);
        await detector.Received(1).SmokeDetected();
    }

    [Fact]
    public async Task ClearDevice_clears_that_detector()
    {
        var detector = Detector("3");

        var result = await DeviceManagerEndpointExtensions.ClearDevice(_proxies, "3");

        Assert.IsType<NoContent>(result);
        await detector.Received(1).ClearAlarm();
    }

    [Fact]
    public async Task TriggerAll_goes_through_the_manager()
    {
        var manager = Manager();

        Assert.IsType<NoContent>(await DeviceManagerEndpointExtensions.TriggerAll(_proxies));

        await manager.Received(1).TriggerAlarmForAllDetectors();
    }

    [Fact]
    public async Task ClearAll_goes_through_the_manager()
    {
        var manager = Manager();

        Assert.IsType<NoContent>(await DeviceManagerEndpointExtensions.ClearAll(_proxies));

        await manager.Received(1).ClearAlarmForAllDetectors();
    }
}
