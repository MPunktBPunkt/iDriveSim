using FluentAssertions;
using iDriveSim.Core.Events;
using iDriveSim.Core.State;

namespace iDriveSim.Core.Tests;

public class HuStateMachineTests
{
    [Fact]
    public void Reset_reaches_idle()
    {
        var sm = new HuStateMachine();
        sm.Reset("test");
        sm.Current.Should().Be(HuState.Idle);
    }

    [Fact]
    public void Bcl_ready_path_from_events()
    {
        var sm = new HuStateMachine();
        sm.Reset("test");
        var sid = "s1";
        sm.Publish(new BluetoothBecameDiscoverable(DateTimeOffset.UtcNow, sid, "test"));
        sm.Publish(new BluetoothPeerConnected(DateTimeOffset.UtcNow, sid, "test"));
        sm.Publish(new SessionNegotiationStarted(DateTimeOffset.UtcNow, sid, "test"));
        sm.Publish(new BclSessionReady(DateTimeOffset.UtcNow, sid, "test"));
        sm.Current.Should().Be(HuState.BclReady);
    }

    [Fact]
    public void Invalid_transition_is_rejected()
    {
        var sm = new HuStateMachine(HuState.Boot);
        sm.TryTransition(HuState.BclReady, "skip", "test").Should().BeFalse();
        sm.Current.Should().Be(HuState.Boot);
    }
}
