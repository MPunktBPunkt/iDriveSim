using iDriveSim.Core.Diagnostics;
using iDriveSim.Core.Media;
using iDriveSim.Core.Navigation;
using iDriveSim.Core.Runtime;
using iDriveSim.Core.Time;

namespace iDriveSim.Core.Tests;

public class LabMenuLifecycleTests
{
    private readonly FakeClock _clock = new(DateTimeOffset.UnixEpoch);
    private readonly List<LabMenuInput> _inputs = [];
    private readonly HuRuntime _runtime;
    private readonly Guid _token = Guid.NewGuid();
    private const string Source = "lab.menu.example";

    public LabMenuLifecycleTests()
    {
        _runtime = new(_clock, new DiagnosticEventCollector());
        Assert.True(_runtime.RegisterLabMenu(_token, "example", "Beispiel", _inputs.Add));
    }

    private LabMenuInput Open()
    {
        _runtime.Apply(ControllerAction.Media);
        for (int i = 0; i < _runtime.State.Media.Sources.Count && _runtime.State.Navigation.SelectedItemId != Source; i++)
            _runtime.Apply(ControllerAction.RotateClockwise);
        Assert.Equal(Source, _runtime.State.Navigation.SelectedItemId);
        _runtime.Apply(ControllerAction.Press);
        return _inputs[^1];
    }

    [Theory]
    [InlineData(ControllerAction.Menu, ScreenIds.HomeTiles)]
    [InlineData(ControllerAction.Com, ScreenIds.Communication)]
    [InlineData(ControllerAction.Media, ScreenIds.MediaSources)]
    public void Shortcuts_discard_pending_replies_without_removing_source(ControllerAction shortcut, string screen)
    {
        var input = Open();
        _runtime.Apply(shortcut);
        Assert.False(_runtime.ApplyLabMenuReply(_token, input.RequestId, null));
        Assert.Equal(screen, _runtime.ProjectCurrentScreen()!.Id);
        Assert.Contains(_runtime.State.Media.Sources, s => s.Id == Source);
    }

    [Fact]
    public void Timeout_returns_focus_and_old_connection_cannot_change_new_session()
    {
        var first = Open();
        _runtime.Apply(ControllerAction.Press);
        _runtime.Apply(ControllerAction.Back);
        Assert.Single(_inputs);
        _clock.Advance(TimeSpan.FromSeconds(11));
        Assert.Equal(Source, _runtime.ProjectCurrentScreen()!.SelectedItemId);
        Assert.False(_runtime.ApplyLabMenuReply(_token, first.RequestId, null));

        var other = Guid.NewGuid();
        Assert.False(_runtime.RegisterLabMenu(other, "example", "Duplicate", _inputs.Add));
        _runtime.UnregisterLabMenu(_token);
        Assert.True(_runtime.RegisterLabMenu(other, "example", "Neustart", _inputs.Add));
        var next = Open();
        _runtime.UnregisterLabMenu(_token);
        Assert.False(_runtime.ApplyLabMenuReply(_token, next.RequestId, null));
        Assert.False(_runtime.ApplyLabMenuReply(other, first.RequestId, null));
        Assert.True(_runtime.ApplyLabMenuReply(other, next.RequestId,
            new("empty", "Leer", [new("off", "Inaktiv", false)], null, null)));
        _runtime.Apply(ControllerAction.RotateClockwise);
        _runtime.Apply(ControllerAction.Press);
        Assert.Null(_runtime.ProjectCurrentScreen()!.SelectedItemId);
        Assert.Equal(next, _inputs[^1]);
        _runtime.Apply(ControllerAction.Back);
        Assert.Equal("empty", _inputs[^1].PageId);
    }

    [Fact]
    public void Catalog_swaps_and_phone_disconnect_never_resurrect_a_disconnected_app()
    {
        _runtime.Apply(ControllerAction.AaidriveConnected);
        _runtime.ApplyPhoneConnectedCatalog([]);
        _runtime.Apply(ControllerAction.AaidriveDisconnected);
        var phone = new PhoneMediaSession("one", "test", "observed", null, 0, [], 0, 0, null, 0, null, null);
        _runtime.ApplyPhoneSession(phone);
        var input = Open();
        _runtime.EndPhoneSession(phone.SessionId);
        Assert.True(_runtime.ApplyLabMenuReply(_token, input.RequestId, null));
        Assert.Equal(Source, _runtime.ProjectCurrentScreen()!.SelectedItemId);
        _runtime.ApplyPhoneSession(phone);
        _runtime.UnregisterLabMenu(_token);
        _runtime.EndPhoneSession(phone.SessionId);
        Assert.DoesNotContain(_runtime.State.Media.Sources, s => s.Id == Source);
    }
}
