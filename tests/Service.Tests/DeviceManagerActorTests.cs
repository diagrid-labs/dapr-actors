using Dapr.Actors;
using Dapr.Actors.Client;
using Dapr.Actors.Runtime;
using NSubstitute;
using SmartDevice.Service;

namespace Service.Tests;

// StateManager has a protected setter, so a subclass swaps in the substitute.
internal sealed class TestableDeviceManagerActor : DeviceManagerActor
{
    public TestableDeviceManagerActor(ActorHost host, IActorStateManager state) : base(host) => StateManager = state;
}

public class DeviceManagerActorTests
{
    private readonly IActorStateManager _state = Substitute.For<IActorStateManager>();
    private readonly IActorProxyFactory _proxies = Substitute.For<IActorProxyFactory>();
    private readonly ActorTimerManager _timers = Substitute.For<ActorTimerManager>();
    private readonly DeviceManagerActor _actor;

    public DeviceManagerActorTests()
    {
        var host = ActorHost.CreateForTest<DeviceManagerActor>(new ActorTestOptions
        {
            ActorId = DeviceManagerActor.SingletonId,
            ProxyFactory = _proxies,
            TimerManager = _timers,
        });
        _actor = new TestableDeviceManagerActor(host, _state);
    }

    private ISmokeDetectorActor DetectorProxy(string id)
    {
        var detector = Substitute.For<ISmokeDetectorActor>();
        _proxies.CreateActorProxy<ISmokeDetectorActor>(
            Arg.Is<ActorId>(a => a.GetId() == id), SmokeDetectorActor.Name).Returns(detector);
        return detector;
    }

    private void GivenRegistered(params string[] ids) =>
        _state.TryGetStateAsync<string[]>("device-ids", Arg.Any<CancellationToken>())
            .Returns(new ConditionalValue<string[]>(true, ids));

    [Fact]
    public void Constants_have_the_expected_values()
    {
        Assert.Equal("device-manager", DeviceManagerActor.Name);
        Assert.Equal("device-manager", DeviceManagerActor.SingletonId.GetId());
        Assert.Equal(TimeSpan.FromSeconds(5), DeviceManagerActor.DefaultAlarmDuration);
    }

    [Fact]
    public async Task ListDeviceIds_is_empty_when_nothing_is_stored()
    {
        _state.TryGetStateAsync<string[]>("device-ids", Arg.Any<CancellationToken>())
            .Returns(new ConditionalValue<string[]>(false, null!));

        Assert.Empty(await _actor.ListDeviceIds());
    }

    [Fact]
    public async Task ListDeviceIds_returns_the_stored_ids()
    {
        GivenRegistered("1", "2");

        Assert.Equal(["1", "2"], await _actor.ListDeviceIds());
    }

    [Fact]
    public async Task RegisterDeviceAsync_initializes_the_detector_and_stores_the_id()
    {
        GivenRegistered("1");
        var detector = DetectorProxy("2");

        var result = await _actor.RegisterDeviceAsync("2", "Kitchen");

        Assert.Same(detector, result);
        await detector.Received(1).Initialize("Kitchen");
        await _state.Received(1).SetStateAsync("device-ids", Arg.Is<string[]>(ids => ids.SequenceEqual(new[] { "1", "2" })), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RegisterDeviceAsync_stores_the_first_id_when_nothing_is_stored()
    {
        _state.TryGetStateAsync<string[]>("device-ids", Arg.Any<CancellationToken>())
            .Returns(new ConditionalValue<string[]>(false, null!));
        DetectorProxy("1");

        await _actor.RegisterDeviceAsync("1", "Hall");

        await _state.Received(1).SetStateAsync("device-ids", Arg.Is<string[]>(ids => ids.SequenceEqual(new[] { "1" })), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RegisterDeviceAsync_rejects_a_duplicate_id()
    {
        GivenRegistered("1");
        var detector = DetectorProxy("1");

        var ex = await Assert.ThrowsAsync<ArgumentException>(() => _actor.RegisterDeviceAsync("1", "Kitchen"));

        Assert.Equal("Device with ID 1 is already registered.", ex.Message);
        await detector.DidNotReceiveWithAnyArgs().Initialize(default!);
    }

    [Fact]
    public async Task TriggerAlarmForAllDetectors_sounds_every_alarm_and_registers_a_one_shot_reminder()
    {
        GivenRegistered("1", "2");
        var d1 = DetectorProxy("1");
        var d2 = DetectorProxy("2");

        await _actor.TriggerAlarmForAllDetectors();

        await d1.Received(1).SoundAlarm();
        await d2.Received(1).SoundAlarm();
        await _timers.Received(1).RegisterReminderAsync(Arg.Is<ActorReminder>(r =>
            r.Name == "clear-alarms"
            && r.DueTime == TimeSpan.FromSeconds(5)
            && r.Period == TimeSpan.FromMilliseconds(-1)
            && r.ActorId.GetId() == "device-manager"));
    }

    [Fact]
    public async Task ClearAlarmForAllDetectors_clears_every_alarm_and_unregisters_a_pending_reminder()
    {
        GivenRegistered("1", "2");
        var d1 = DetectorProxy("1");
        var d2 = DetectorProxy("2");
        _timers.GetReminderAsync(Arg.Any<ActorReminderToken>())
            .Returns(new ActorReminder(DeviceManagerActor.Name, DeviceManagerActor.SingletonId, "clear-alarms", null!, TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(-1)));

        await _actor.ClearAlarmForAllDetectors();

        await _timers.Received(1).UnregisterReminderAsync(Arg.Is<ActorReminderToken>(t => t.Name == "clear-alarms"));
        await d1.Received(1).ClearAlarm();
        await d2.Received(1).ClearAlarm();
    }

    [Fact]
    public async Task ClearAlarmForAllDetectors_still_clears_when_there_is_no_reminder()
    {
        GivenRegistered("1");
        var d1 = DetectorProxy("1");
        _timers.GetReminderAsync(Arg.Any<ActorReminderToken>()).Returns(Task.FromResult<IActorReminder>(null!));

        await _actor.ClearAlarmForAllDetectors();

        await _timers.DidNotReceiveWithAnyArgs().UnregisterReminderAsync(default!);
        await d1.Received(1).ClearAlarm();
    }

    [Fact]
    public async Task ReceiveReminderAsync_clears_all_alarms_for_the_clear_alarms_reminder()
    {
        GivenRegistered("1");
        var d1 = DetectorProxy("1");

        await _actor.ReceiveReminderAsync("clear-alarms", [], TimeSpan.Zero, TimeSpan.Zero);

        await d1.Received(1).ClearAlarm();
    }

    [Fact]
    public async Task ReceiveReminderAsync_ignores_other_reminders()
    {
        GivenRegistered("1");
        var d1 = DetectorProxy("1");

        await _actor.ReceiveReminderAsync("something-else", [], TimeSpan.Zero, TimeSpan.Zero);

        await d1.DidNotReceive().ClearAlarm();
    }
}
