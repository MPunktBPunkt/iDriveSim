namespace iDriveSim.Bcl.Etch;

/// <summary>
/// Behavioral HU model for Music RHMI (Handle 23).
/// Input → state machine → expected events / setData emissions.
/// Distinct from raw Trace Replay.
/// </summary>
public sealed class RhmiBehavioralSimulator
{
    private readonly List<RhmiSemanticEvent> _emitted = [];
    private readonly HashSet<int> _actionsSeen = [];
    private readonly HashSet<int> _eventsSeen = [];
    private readonly HashSet<int> _modelsTouched = [];

    public RhmiBehavioralSimulator(SimulatorMode mode = SimulatorMode.BehavioralSim, bool seedB3 = true)
    {
        Mode = mode;
        if (seedB3)
        {
            Apps.SeedB3FieldHandles();
            Resources.SeedMusicDescriptionFromB3();
        }
    }

    public SimulatorMode Mode { get; }
    public RhmiMusicState Music { get; } = new();
    public RhmiResourceCache Resources { get; } = new();
    public RhmiApplicationRegistry Apps { get; } = new();
    public AmAppCatalog AmApps { get; } = new();
    public bool SasLoginAccepted { get; private set; }
    public bool MusicHandleCreated { get; private set; }
    public bool MusicInitialized { get; private set; }

    public int SetDataSeen { get; private set; }
    public int SetPropertySeen { get; private set; }
    public IReadOnlyList<RhmiSemanticEvent> Emitted => _emitted;
    public IReadOnlyCollection<int> ActionsSeen => _actionsSeen;
    public IReadOnlyCollection<int> EventsSeen => _eventsSeen;
    public IReadOnlyCollection<int> ModelsTouched => _modelsTouched;

    public void AcceptSasLogin() => SasLoginAccepted = true;

    public void ApplySemantic(RhmiSemanticEvent ev)
    {
        switch (ev.Event)
        {
            case "sas_login_accepted":
                AcceptSasLogin();
                break;
            case "rhmi_create" when ev.Handle is int h:
                if (!string.IsNullOrEmpty(ev.AppId))
                {
                    Apps.Register(h, ev.AppId);
                }

                if (Apps.IsMusicHandle(h))
                {
                    MusicHandleCreated = true;
                }

                break;
            case "checkResource":
                Resources.Check(ev.DigestMd5);
                break;
            case "initialize" when ev.Handle is int hi && Apps.IsMusicHandle(hi):
                MusicInitialized = true;
                break;
            case "am_registerApp":
                AmApps.Register(new AmAppRegistration(
                    ev.Name ?? "?",
                    ev.Category,
                    ev.Package,
                    Field5: null));
                break;
            case "setData" when ev.Handle is int hs && ev.ModelId is int mid:
                ApplySetData(hs, mid, ev.Value);
                break;
            case "setProperty":
                SetPropertySeen++;
                break;
            case "triggerEvent" when ev.EventId is int eid:
                _eventsSeen.Add(eid);
                break;
            case "ackAction" when ev.ActionId is int aid:
                ApplyAction(aid);
                break;
        }
    }

    public void ApplySetData(int handle, int modelId, string? value)
    {
        SetDataSeen++;
        _modelsTouched.Add(modelId);
        if (!Apps.IsMusicHandle(handle))
        {
            return;
        }

        Music.ApplySetData(modelId, value);
        if (Mode == SimulatorMode.BehavioralSim
            && modelId is MusicRhmiSpine.ModelSource
                or MusicRhmiSpine.ModelArtist
                or MusicRhmiSpine.ModelTitle)
        {
            MaybeEmitNowPlayingEvents();
        }
    }

    public void ApplyAction(int actionId)
    {
        _actionsSeen.Add(actionId);
        if (Mode != SimulatorMode.BehavioralSim)
        {
            return;
        }

        // Mirror Field: actions 336/248 are part of the NP interaction path.
        if (actionId is MusicRhmiSpine.ActionCombined or MusicRhmiSpine.ActionRa)
        {
            _emitted.Add(new RhmiSemanticEvent
            {
                Layer = "rhmi",
                Event = "action_ack",
                Handle = MusicRhmiSpine.MusicHandle,
                ActionId = actionId,
            });
        }
    }

    /// <summary>
    /// Behavioral: when NP spine is complete, emit multimediaInfo + statusbar
    /// (Field events 660 / 661) if not yet emitted.
    /// </summary>
    public IReadOnlyList<RhmiSemanticEvent> MaybeEmitNowPlayingEvents()
    {
        if (!Music.HasMinimalNowPlayingSpine())
        {
            return Array.Empty<RhmiSemanticEvent>();
        }

        var created = new List<RhmiSemanticEvent>();
        if (_eventsSeen.Add(MusicRhmiSpine.EventMultimediaInfo))
        {
            var ev = new RhmiSemanticEvent
            {
                Layer = "rhmi",
                Event = "triggerEvent",
                Handle = MusicRhmiSpine.MusicHandle,
                EventId = MusicRhmiSpine.EventMultimediaInfo,
                Name = "multimediaInfo",
            };
            _emitted.Add(ev);
            created.Add(ev);
        }

        if (_eventsSeen.Add(MusicRhmiSpine.EventStatusbar))
        {
            var ev = new RhmiSemanticEvent
            {
                Layer = "rhmi",
                Event = "triggerEvent",
                Handle = MusicRhmiSpine.MusicHandle,
                EventId = MusicRhmiSpine.EventStatusbar,
                Name = "statusbar",
            };
            _emitted.Add(ev);
            created.Add(ev);
        }

        return created;
    }

    /// <summary>
    /// Produce the setData calls a minimal Music client would send for current state.
    /// Used by BehavioralSim (not TraceReplay).
    /// </summary>
    public IReadOnlyList<(int ModelId, string Value)> BuildNowPlayingSetData()
    {
        var list = new List<(int, string)>();
        if (!string.IsNullOrEmpty(Music.Source))
        {
            list.Add((MusicRhmiSpine.ModelSource, Music.Source));
        }

        if (!string.IsNullOrEmpty(Music.Artist))
        {
            list.Add((MusicRhmiSpine.ModelArtist, Music.Artist));
        }

        if (!string.IsNullOrEmpty(Music.Title))
        {
            list.Add((MusicRhmiSpine.ModelAlbumOrTitle, Music.Title));
            list.Add((MusicRhmiSpine.ModelTitle, Music.Title));
        }

        return list;
    }

    public bool MatchesB3MinimalSpine() =>
        SasLoginAccepted
        && MusicHandleCreated
        && Music.HasMinimalNowPlayingSpine()
        && MusicRhmiSpine.MinimalEventIds.All(_eventsSeen.Contains)
        && MusicRhmiSpine.MinimalActionIds.All(_actionsSeen.Contains);
}
