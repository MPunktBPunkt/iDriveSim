using FluentAssertions;
using iDriveSim.Core.Diagnostics;
using iDriveSim.Core.Evidence;
using iDriveSim.Core.Media;
using iDriveSim.Core.Navigation;
using iDriveSim.Core.Runtime;
using iDriveSim.Core.Time;

namespace iDriveSim.Core.Tests;

public class HuRuntimeMediaSourcesTests
{
    private static (HuRuntime Runtime, DiagnosticEventCollector Diagnostics, FakeClock Clock) CreateSut()
    {
        var clock = new FakeClock(new DateTimeOffset(2026, 11, 19, 14, 52, 0, TimeSpan.Zero));
        var diagnostics = new DiagnosticEventCollector();
        var runtime = new HuRuntime(clock, diagnostics, () => diagnostics.NextId());
        return (runtime, diagnostics, clock);
    }

    [Fact]
    public void Initial_state_projects_six_sources_with_fm_active_and_selected()
    {
        var (runtime, _, _) = CreateSut();
        var state = runtime.State;
        var screen = runtime.ProjectMediaSources();

        state.Navigation.CurrentScreenId.Should().Be(ScreenIds.MediaSources);
        state.Media.ActiveSourceId.Should().Be(FakeMediaSourceProvider.FmId);
        state.Navigation.SelectedItemId.Should().Be(FakeMediaSourceProvider.FmId);

        state.Media.Sources.Select(s => s.Label).Should().Equal(
            "Gespeicherte Sender", "FM", "AM", "CD", "hu-probe", "PiDrive");

        screen.Id.Should().Be(ScreenIds.MediaSources);
        screen.Items.Should().HaveCount(6);
        screen.SelectedItemId.Should().Be(FakeMediaSourceProvider.FmId);
        screen.Items.Single(i => i.Id == FakeMediaSourceProvider.FmId).Status.Should().Be("active");
        screen.Items.Where(i => i.Status == "active").Should().ContainSingle();
    }

    [Fact]
    public void RotateClockwise_moves_selection_fm_to_am_keeps_active_fm()
    {
        var (runtime, diagnostics, _) = CreateSut();

        runtime.Apply(ControllerAction.RotateClockwise);

        runtime.State.Navigation.SelectedItemId.Should().Be(FakeMediaSourceProvider.AmId);
        runtime.State.Media.ActiveSourceId.Should().Be(FakeMediaSourceProvider.FmId);

        var screen = runtime.ProjectMediaSources();
        screen.SelectedItemId.Should().Be(FakeMediaSourceProvider.AmId);
        screen.Items.Single(i => i.Id == FakeMediaSourceProvider.FmId).Status.Should().Be("active");
        screen.Items.Single(i => i.Id == FakeMediaSourceProvider.AmId).Status.Should().BeNull();

        var events = diagnostics.Snapshot();
        events.Should().Contain(e => e.EventType == "controller-action" && e.Trigger == nameof(ControllerAction.RotateClockwise));
        events.Should().Contain(e =>
            e.EventType == "selection-changed"
            && e.StateBefore == FakeMediaSourceProvider.FmId
            && e.StateAfter == FakeMediaSourceProvider.AmId);
    }

    [Fact]
    public void RotateCounterClockwise_from_fm_clamps_at_first_selectable()
    {
        var (runtime, diagnostics, _) = CreateSut();
        // FM is index 1; counter-clockwise goes to Gespeicherte Sender, then clamps.
        runtime.Apply(ControllerAction.RotateCounterClockwise);
        runtime.State.Navigation.SelectedItemId.Should().Be(FakeMediaSourceProvider.SavedStationsId);

        runtime.Apply(ControllerAction.RotateCounterClockwise);
        runtime.State.Navigation.SelectedItemId.Should().Be(FakeMediaSourceProvider.SavedStationsId);
        runtime.State.Media.ActiveSourceId.Should().Be(FakeMediaSourceProvider.FmId);

        diagnostics.Snapshot().Should().Contain(e =>
            e.EventType == "selection-unchanged" && e.Reason == "Clamped at list edge");
    }

    [Fact]
    public void RotateClockwise_sequence_reaches_pidrive_then_clamps()
    {
        var (runtime, _, _) = CreateSut();

        // FM → AM → CD → hu-probe → PiDrive → clamp
        runtime.Apply(ControllerAction.RotateClockwise);
        runtime.Apply(ControllerAction.RotateClockwise);
        runtime.Apply(ControllerAction.RotateClockwise);
        runtime.Apply(ControllerAction.RotateClockwise);
        runtime.State.Navigation.SelectedItemId.Should().Be(FakeMediaSourceProvider.PiDriveId);

        runtime.Apply(ControllerAction.RotateClockwise);
        runtime.State.Navigation.SelectedItemId.Should().Be(FakeMediaSourceProvider.PiDriveId);
        runtime.State.Media.ActiveSourceId.Should().Be(FakeMediaSourceProvider.FmId);
    }

    [Fact]
    public void Dynamic_source_is_projected_and_selectable_without_projector_change()
    {
        var (runtime, _, _) = CreateSut();
        var extra = new MediaSource(
            "source.test-extra",
            "Test Extra",
            "usb",
            "source",
            Evidence: EvidenceMetadata.Field("test"));

        runtime.AddMediaSource(extra);

        // Move selection to end: FM→AM→CD→hu-probe→PiDrive→Test Extra
        for (var i = 0; i < 5; i++)
        {
            runtime.Apply(ControllerAction.RotateClockwise);
        }

        runtime.State.Navigation.SelectedItemId.Should().Be("source.test-extra");
        var screen = runtime.ProjectMediaSources();
        screen.Items.Should().Contain(i => i.Id == "source.test-extra" && i.Label == "Test Extra");
        screen.SelectedItemId.Should().Be("source.test-extra");
        screen.Items.Should().HaveCount(7);
    }

    [Fact]
    public void Diagnostic_events_have_timestamp_type_source_and_preserve_order()
    {
        var (runtime, diagnostics, clock) = CreateSut();

        runtime.Apply(ControllerAction.RotateClockwise);
        clock.Advance(TimeSpan.FromMilliseconds(10));
        runtime.Apply(ControllerAction.RotateClockwise);

        var events = diagnostics.Snapshot();
        events.Should().NotBeEmpty();
        events.Should().OnlyContain(e =>
            !string.IsNullOrWhiteSpace(e.Id)
            && e.Timestamp != default
            && !string.IsNullOrWhiteSpace(e.EventType)
            && !string.IsNullOrWhiteSpace(e.Source));

        var selectionEvents = events.Where(e => e.EventType == "selection-changed").ToList();
        selectionEvents.Should().HaveCount(2);
        selectionEvents[0].StateBefore.Should().Be(FakeMediaSourceProvider.FmId);
        selectionEvents[0].StateAfter.Should().Be(FakeMediaSourceProvider.AmId);
        selectionEvents[1].StateBefore.Should().Be(FakeMediaSourceProvider.AmId);
        selectionEvents[1].StateAfter.Should().Be(FakeMediaSourceProvider.CdId);

        // controller-action precedes selection-changed for each Apply
        var eventList = events.ToList();
        var firstActionIndex = eventList.FindIndex(e => e.EventType == "controller-action");
        var firstSelectionIndex = eventList.FindIndex(e => e.EventType == "selection-changed");
        firstActionIndex.Should().BeLessThan(firstSelectionIndex);
    }

    [Fact]
    public void Active_source_and_selection_remain_independent()
    {
        var (runtime, _, _) = CreateSut();
        runtime.Apply(ControllerAction.RotateClockwise);

        runtime.State.Media.ActiveSourceId.Should().Be(FakeMediaSourceProvider.FmId);
        runtime.State.Navigation.SelectedItemId.Should().Be(FakeMediaSourceProvider.AmId);

        var screen = runtime.ProjectMediaSources();
        screen.Items.Single(i => i.Status == "active").Id.Should().Be(FakeMediaSourceProvider.FmId);
        screen.SelectedItemId.Should().Be(FakeMediaSourceProvider.AmId);
    }

    [Fact]
    public void Rotate_skips_non_selectable_entries()
    {
        var clock = new FakeClock(DateTimeOffset.UtcNow);
        var diagnostics = new DiagnosticEventCollector();
        var sources = new List<MediaSource>
        {
            new("source.a", "A", "radio", "source"),
            new("source.b", "B", "radio", "source", Selectable: false),
            new("source.c", "C", "radio", "source")
        };
        var initial = new HuRuntimeState(
            clock.UtcNow,
            NavigationState.ForMediaSources("source.a", 0),
            new MediaState(sources, ActiveSourceId: "source.a"));
        var runtime = new HuRuntime(clock, diagnostics, () => diagnostics.NextId(), initial);

        runtime.Apply(ControllerAction.RotateClockwise);

        runtime.State.Navigation.SelectedItemId.Should().Be("source.c");
    }

    [Fact]
    public void Evidence_status_field_is_available_for_photo_backed_sources()
    {
        var sources = FakeMediaSourceProvider.CreateDefaultSources();
        sources.Should().OnlyContain(s => s.Evidence != null);
        sources.Select(s => s.Evidence!.Status).Should().OnlyContain(s => s == EvidenceStatus.Field);
    }
}
