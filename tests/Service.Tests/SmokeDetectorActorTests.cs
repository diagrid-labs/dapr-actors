using Dapr.Actors;
using Dapr.Actors.Client;
using Dapr.Actors.Runtime;
using Microsoft.AspNetCore.SignalR;
using NSubstitute;
using SmartDevice.Service;
using SmartDevice.Service.WireType;

namespace Service.Tests;

// StateManager has a protected setter, so a subclass swaps in the substitute.
internal sealed class TestableSmokeDetectorActor : SmokeDetectorActor
{
    public TestableSmokeDetectorActor(ActorHost host, IHubContext<DeviceManagerHub> hub, IActorStateManager state) : base(host, hub) => StateManager = state;
}

public class SmokeDetectorActorTests
{
    private readonly IActorStateManager _state = Substitute.For<IActorStateManager>();
    private readonly IActorProxyFactory _proxies = Substitute.For<IActorProxyFactory>();
    private readonly IHubContext<DeviceManagerHub> _hub = Substitute.For<IHubContext<DeviceManagerHub>>();
    private readonly IClientProxy _group = Substitute.For<IClientProxy>();
    private readonly TestableSmokeDetectorActor _actor;

    public SmokeDetectorActorTests()
    {
        _hub.Clients.Group("device-manager").Returns(_group);
        var host = ActorHost.CreateForTest<SmokeDetectorActor>(new ActorTestOptions
        {
            ActorId = new ActorId("7"),
            ProxyFactory = _proxies,
        });
        _actor = new TestableSmokeDetectorActor(host, _hub, _state);
    }

    private void GivenData(string location, string status) =>
        _state.GetStateAsync<SmokeDetectorData>("device-data", Arg.Any<CancellationToken>())
            .Returns(new SmokeDetectorData { Location = location, Status = status });

    private SmokeDetectorStatus? BroadcastStatus()
    {
        var call = _group.ReceivedCalls().Single();
        Assert.Equal(nameof(IClientProxy.SendCoreAsync), call.GetMethodInfo().Name);
        var args = call.GetArguments();
        Assert.Equal("detector-status-update", args[0]);
        return (SmokeDetectorStatus?)((object?[])args[1]!).Single();
    }

    [Fact]
    public void Name_is_smoke_detector() => Assert.Equal("smoke-detector", SmokeDetectorActor.Name);

    [Fact]
    public async Task Initialize_stores_a_ready_detector_with_its_location()
    {
        await _actor.Initialize("Kitchen");

        await _state.Received(1).SetStateAsync("device-data",
            Arg.Is<SmokeDetectorData>(d => d.Location == "Kitchen" && d.Status == "ready"),
            Arg.Any<CancellationToken>());
        await _group.DidNotReceiveWithAnyArgs().SendCoreAsync(default!, default!, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task GetData_returns_the_stored_data()
    {
        GivenData("Hall", "ready");

        var data = await _actor.GetData();

        Assert.Equal("Hall", data.Location);
        Assert.Equal("ready", data.Status);
    }

    [Fact]
    public async Task SoundAlarm_sets_the_status_to_alarm_and_broadcasts_it()
    {
        GivenData("Hall", "ready");

        await _actor.SoundAlarm();

        await _state.Received(1).SetStateAsync("device-data",
            Arg.Is<SmokeDetectorData>(d => d.Location == "Hall" && d.Status == "alarm"),
            Arg.Any<CancellationToken>());
        var status = BroadcastStatus();
        Assert.Equal(new SmokeDetectorStatus { Id = "7", Location = "Hall", Status = "alarm" }, status);
    }

    [Fact]
    public async Task ClearAlarm_sets_the_status_to_ready_and_broadcasts_it()
    {
        GivenData("Hall", "alarm");

        await _actor.ClearAlarm();

        await _state.Received(1).SetStateAsync("device-data",
            Arg.Is<SmokeDetectorData>(d => d.Location == "Hall" && d.Status == "ready"),
            Arg.Any<CancellationToken>());
        var status = BroadcastStatus();
        Assert.Equal(new SmokeDetectorStatus { Id = "7", Location = "Hall", Status = "ready" }, status);
    }

    [Fact]
    public async Task SmokeDetected_asks_the_manager_to_trigger_every_detector()
    {
        var manager = Substitute.For<IDeviceManagerActor>();
        _proxies.CreateActorProxy<IDeviceManagerActor>(
            Arg.Is<ActorId>(a => a.GetId() == "device-manager"), "device-manager").Returns(manager);

        await _actor.SmokeDetected();

        await manager.Received(1).TriggerAlarmForAllDetectors();
    }
}
