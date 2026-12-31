using System.Security.Cryptography;

namespace iDriveSim.Bcl.Etch;

/// <summary>One image taken from a phone Etch message. <see cref="Id"/> is the SHA-256 prefix.</summary>
public sealed record WireImage(string Id, string Label, string Kind, string ContentType, byte[] Bytes);

/// <summary>Latest IMAGEDATA frame from screen mirror / fullscreen image model.</summary>
public sealed record RhmiLiveFrameSnapshot(
    int Handle,
    int ModelId,
    string ContentType,
    byte[] Bytes,
    DateTimeOffset UpdatedAt);

/// <summary>
/// Behavioral HU model for Music RHMI (Handle 23) + Music E2E planes (AV / Audio).
/// Input → state machine → expected events / setData emissions.
/// Distinct from raw Trace Replay.
/// </summary>
public sealed class RhmiBehavioralSimulator
{
    public const int MaxWireImages = 64;

    private readonly List<RhmiSemanticEvent> _emitted = [];
    private readonly HashSet<int> _actionsSeen = [];
    private readonly HashSet<int> _eventsSeen = [];
    private readonly HashSet<int> _modelsTouched = [];
    private readonly List<WireImage> _images = [];
    private readonly object _imageGate = new();
    private readonly HashSet<int> _initializedHandles = [];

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
    public RhmiLayoutBook Layouts { get; } = new();

    public MusicSessionPhase Phase { get; private set; } = MusicSessionPhase.Idle;
    public AvControlState Av { get; private set; } = AvControlState.Idle;
    public AudioPlaneStatus Audio { get; private set; } = AudioPlaneStatus.Unknown;

    public bool SasLoginAccepted { get; private set; }
    public bool MusicHandleCreated { get; private set; }
    public bool MusicInitialized { get; private set; }
    public bool CapsSeen { get; private set; }
    public bool MusicEntryTriggered { get; private set; }
    public bool AvSetupFollows { get; private set; }
    public bool PlaylistPathTriggered { get; private set; }
    public bool PlayerStateObserved { get; private set; }
    public int? AvHandle { get; private set; }

    /// <summary>Handle returned for the Music app create, distinct from the seeded Field handle 23.</summary>
    public int? RegisteredMusicHandle { get; private set; }

    /// <summary>When set, only <see cref="RegisteredMusicHandle"/> accepts Music setData.</summary>
    public bool RequireMusicRegistration { get; set; }

    /// <summary>Reject setData on unknown models after initialize (env <c>IDRIVESIM_RHMI_STRICT_MODELS</c>).</summary>
    public bool StrictModels { get; set; }

    /// <summary>Shell setData MISSING in navigation <c>audioHmiState</c> (env <c>IDRIVESIM_RHMI_STRICT_STATE</c>).</summary>
    public bool StrictState { get; set; }

    public int SetDataSeen { get; private set; }
    public int ImageDataSeen { get; private set; }
    public int ImageIdSeen { get; private set; }
    public RhmiLiveFrameSnapshot? LastLiveFrame { get; private set; }
    public int SetPropertySeen { get; private set; }

    public IReadOnlyList<WireImage> Images
    {
        get
        {
            lock (_imageGate)
            {
                return _images.ToArray();
            }
        }
    }

    public int ImageCount
    {
        get
        {
            lock (_imageGate)
            {
                return _images.Count;
            }
        }
    }

    /// <summary>
    /// Keep PNG/JPEG bytes from this message. The first image uses <paramref name="kind"/>
    /// (icon, cover, graphic, resource); further images in the same message are graphics.
    /// Returns the first image id.
    /// </summary>
    public string? NoteImages(ReadOnlySpan<byte> message, string label, string kind)
    {
        string? first = null;
        var index = 0;
        foreach (var image in EtchImageScanner.Extract(message))
        {
            var useKind = index == 0 ? kind : kind is "icon" or "cover" ? "graphic" : kind;
            var id = NoteImage(image.Bytes, image.ContentType, label, useKind);
            first ??= id;
            index++;
        }

        return first;
    }

    private string NoteImage(byte[] bytes, string contentType, string label, string kind)
    {
        var id = Convert.ToHexString(SHA256.HashData(bytes))[..16].ToLowerInvariant();
        var trimmed = string.IsNullOrWhiteSpace(label) ? kind : label.Trim();
        if (trimmed.Length > 80)
        {
            trimmed = trimmed[..80];
        }

        lock (_imageGate)
        {
            var existing = _images.FindIndex(image => image.Id == id);
            if (existing >= 0)
            {
                var current = _images[existing];
                var nextKind = Rank(kind) >= Rank(current.Kind) ? kind : current.Kind;
                var nextLabel = Rank(kind) > Rank(current.Kind) ? trimmed : current.Label;
                if (nextKind != current.Kind || nextLabel != current.Label)
                {
                    _images[existing] = current with { Label = nextLabel, Kind = nextKind };
                }

                return id;
            }

            _images.Add(new WireImage(id, trimmed, kind, contentType, bytes));
            while (_images.Count > MaxWireImages)
            {
                var drop = _images.FindIndex(image => image.Kind != "icon");
                _images.RemoveAt(drop < 0 ? 0 : drop);
            }
        }

        return id;
    }

    private static int Rank(string kind) => kind switch
    {
        "icon" => 4,
        "cover" => 3,
        "resource" => 2,
        _ => 1,
    };
    public IReadOnlyList<RhmiSemanticEvent> Emitted => _emitted;
    public IReadOnlyCollection<int> ActionsSeen => _actionsSeen;
    public IReadOnlyCollection<int> EventsSeen => _eventsSeen;
    public IReadOnlyCollection<int> ModelsTouched => _modelsTouched;

    public MusicE2eSnapshot Snapshot() => new(
        Phase,
        Av,
        Audio,
        MusicEntryTriggered,
        AvSetupFollows,
        PlaylistPathTriggered,
        PlayerStateObserved,
        AvHandle);

    public void AcceptSasLogin()
    {
        SasLoginAccepted = true;
        if (Phase is MusicSessionPhase.Idle or MusicSessionPhase.AuthRejected)
        {
            Phase = MusicSessionPhase.Authenticated;
        }
    }

    /// <summary>Valid negative state — Strict reject / auth fail.</summary>
    public void RejectAuth()
    {
        SasLoginAccepted = false;
        Phase = MusicSessionPhase.AuthRejected;
        Emit("sas", "auth_rejected", claim: "NEGATIVE");
    }

    public void NoteRhmiCapabilities()
    {
        CapsSeen = true;
        MaybeAdvanceRhmiReady();
    }

    public void ApplySemantic(RhmiSemanticEvent ev)
    {
        switch (ev.Event)
        {
            case "sas_login_accepted":
                AcceptSasLogin();
                break;
            case "auth_rejected":
                RejectAuth();
                break;
            case "rhmi_capabilities":
                NoteRhmiCapabilities();
                break;
            case "rhmi_create" when ev.Handle is int h:
                if (!string.IsNullOrEmpty(ev.AppId))
                {
                    Apps.Register(h, ev.AppId);
                }

                if (Apps.IsMusicHandle(h))
                {
                    MusicHandleCreated = true;
                    if (Phase is MusicSessionPhase.Authenticated
                        or MusicSessionPhase.RhmiReady
                        or MusicSessionPhase.Idle)
                    {
                        Phase = MusicSessionPhase.MusicCreated;
                    }
                }

                MaybeAdvanceRhmiReady();
                break;
            case "checkResource":
                Resources.Check(ev.DigestMd5);
                break;
            case "initialize" when ev.Handle is int hi && Apps.IsMusicHandle(hi):
                NoteMusicInitialize();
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
            case "av_create":
                OnAvCreate(ev.Handle);
                break;
            case "av_requestConnection":
                OnAvRequestConnection(deny: false);
                break;
            case "av_connectionDenied":
                OnAvRequestConnection(deny: true);
                break;
            case "av_connectionGranted":
                OnAvConnectionGranted(ev.Handle);
                break;
            case "av_playerStateChanged":
                OnAvPlayerStateChanged(ev.Name ?? "PLAY");
                break;
            case "audio_transport":
                ApplyAudioClaim(ev.Claim);
                break;
        }
    }

    public void NoteMusicRegistration(int handle)
    {
        RegisteredMusicHandle = handle;
        Layouts.EnsureMusicLayout(handle);
        MusicHandleCreated = true;
        if (Phase is MusicSessionPhase.Idle
            or MusicSessionPhase.Authenticated
            or MusicSessionPhase.RhmiReady)
        {
            Phase = MusicSessionPhase.MusicCreated;
        }
    }

    /// <summary>Drop displayed Music fields. The registered handle stays.</summary>
    public void ForgetDisplayedContent() => Music.ClearDisplayed();

    public void ApplySetData(int handle, int modelId, string? value) =>
        ApplySetData(new RhmiSetDataCall(handle, modelId, RhmiSetDataValueKind.String, value, null));

    public void ApplySetData(RhmiSetDataCall call)
    {
        ArgumentNullException.ThrowIfNull(call);
        SetDataSeen++;
        _modelsTouched.Add(call.ModelId);

        if (call.Kind == RhmiSetDataValueKind.ImageData && call.ImageBytes is { Length: > 0 } frame)
        {
            ImageDataSeen++;
            var type = call.ImageContentType ?? "application/octet-stream";
            LastLiveFrame = new RhmiLiveFrameSnapshot(
                call.Handle,
                call.ModelId,
                type,
                frame,
                DateTimeOffset.UtcNow);
            NoteImage(frame, type, $"Mirror M{call.ModelId}", "live-frame");
        }
        else if (call.Kind == RhmiSetDataValueKind.ImageId)
        {
            ImageIdSeen++;
            if (call.ResourceId is int toolbarImageId && MusicRhmiSpine.IsToolbarImageIdModel(call.ModelId))
            {
                Music.SetToolbarImageId(call.ModelId, toolbarImageId);
            }
        }

        var previewText = call.Kind == RhmiSetDataValueKind.ImageId && call.ResourceId is int imageId
            ? $"IMAGEID {imageId}"
            : call.StringValue;
        Layouts.NoteModel(call.Handle, call.ModelId, previewText, call.TableRows);

        if (Apps.IsMirrorHandle(call.Handle))
        {
            return;
        }

        // AAIdrive puts the app id inside RHMIMetaData. If that id was not bound at
        // rhmi_create, the first now-playing model still identifies the music handle.
        if (RequireMusicRegistration
            && RegisteredMusicHandle is null
            && MusicRhmiSpine.IsSpineModel(call.ModelId))
        {
            Apps.Register(call.Handle, MusicRhmiSpine.MusicAppId);
            NoteMusicRegistration(call.Handle);
        }

        var accepted = RequireMusicRegistration
            ? RegisteredMusicHandle == call.Handle
            : Apps.IsMusicHandle(call.Handle);
        if (!accepted)
        {
            return;
        }

        if (call.ModelId is MusicRhmiSpine.ModelCover or MusicRhmiSpine.ModelAlbumArtSmall)
        {
            Music.CoverPresent = true;
            Music.NoteUpdate(call.ModelId);
        }
        else if (call.Kind == RhmiSetDataValueKind.ImageId
            && MusicRhmiSpine.IsToolbarImageIdModel(call.ModelId)
            && call.ResourceId is not null)
        {
            Music.NoteUpdate(call.ModelId);
        }
        else if (call.ModelId == MusicRhmiSpine.ModelProgressGauge && call.Gauge is int gauge)
        {
            Music.ProgressGauge = gauge;
            Music.NoteUpdate(call.ModelId);
        }
        else if (call.ModelId == MusicRhmiSpine.ModelPlaylist && call.TableRows is not null)
        {
            Music.SetPlaylist(call.TableRows);
            Music.NoteUpdate(call.ModelId);
        }
        else if (call.StringValue is null
            && call.ModelId is MusicRhmiSpine.ModelSource
                or MusicRhmiSpine.ModelArtist
                or MusicRhmiSpine.ModelAlbumOrTitle
                or MusicRhmiSpine.ModelTitle)
        {
            return;
        }
        else
        {
            Music.ApplySetData(call.ModelId, call.StringValue);
            Music.NoteUpdate(call.ModelId);
        }

        MaybeMarkMusicDataReady();
        if (Mode == SimulatorMode.BehavioralSim
            && call.ModelId is MusicRhmiSpine.ModelSource
                or MusicRhmiSpine.ModelArtist
                or MusicRhmiSpine.ModelTitle)
        {
            MaybeEmitNowPlayingEvents();
        }
    }

    public void NoteSetProperty() => SetPropertySeen++;

    public void NoteRhmiInitialize(int handle)
    {
        _initializedHandles.Add(handle);
        if (Apps.IsMusicHandle(handle))
        {
            NoteMusicInitialize();
        }
    }

    public bool IsInitialized(int handle) => _initializedHandles.Contains(handle);

    public bool ShouldRejectSetData(RhmiSetDataCall call)
    {
        if (call.IsImageIdZero)
        {
            return true;
        }

        if (MusicRhmiSpine.IsToolbarImageIdModel(call.ModelId)
            && call.Kind == RhmiSetDataValueKind.ImageData)
        {
            return true;
        }

        if (!StrictModels || !_initializedHandles.Contains(call.Handle))
        {
            return false;
        }

        if (Apps.IsMirrorHandle(call.Handle) && ScreenMirrorRhmiSpine.IsMirrorModel(call.ModelId))
        {
            return false;
        }

        if (Apps.IsMusicHandle(call.Handle)
            && (MusicRhmiSpine.IsSpineModel(call.ModelId) || MusicRhmiSpine.IsToolbarImageIdModel(call.ModelId)))
        {
            return false;
        }

        if (call.Kind is RhmiSetDataValueKind.ImageData or RhmiSetDataValueKind.ImageId or RhmiSetDataValueKind.TextId)
        {
            return false;
        }

        return !Layouts.KnowsModel(call.Handle, call.ModelId);
    }

    public bool ShouldTreatSetDataAsMissing(RhmiSetDataCall call)
    {
        if (!StrictState || !IsInitialized(call.Handle))
        {
            return false;
        }

        var state = Layouts.GetAudioHmiState(call.Handle);
        return BasicId5ShellModels.ShouldTreatSetDataAsMissing(state, call.ModelId);
    }

    public void NoteMusicInitialize()
    {
        MusicInitialized = true;
        if (MusicHandleCreated
            && Phase is MusicSessionPhase.MusicCreated
                or MusicSessionPhase.RhmiReady
                or MusicSessionPhase.Authenticated)
        {
            Phase = MusicSessionPhase.MusicInitialized;
        }

        MaybeMarkMusicDataReady();
    }

    /// <summary>
    /// Action paths stay separate:
    /// 336 → Music Entry + AV setup follows (name not FACT);
    /// 248 → Apps/Toolbar → Event 660 playlist-related.
    /// </summary>
    public void ApplyAction(int actionId)
    {
        _actionsSeen.Add(actionId);
        if (Mode is not (SimulatorMode.BehavioralSim or SimulatorMode.StateReplay))
        {
            return;
        }

        if (actionId == MusicRhmiSpine.ActionCombined)
        {
            MusicEntryTriggered = true;
            AvSetupFollows = true;
            if (Phase is MusicSessionPhase.MusicDataReady
                or MusicSessionPhase.MusicInitialized
                or MusicSessionPhase.MusicCreated
                or MusicSessionPhase.RhmiReady)
            {
                Phase = MusicSessionPhase.MusicEntry;
            }

            _emitted.Add(new RhmiSemanticEvent
            {
                Layer = "rhmi",
                Event = "music_entry",
                Handle = MusicRhmiSpine.MusicHandle,
                ActionId = actionId,
                Claim = "wire_observed; behavioral_effect=music_entry+av_setup; name=INFERENCE",
            });
            return;
        }

        if (actionId == MusicRhmiSpine.ActionRa)
        {
            PlaylistPathTriggered = true;
            if (_eventsSeen.Add(MusicRhmiSpine.EventMultimediaInfo)
                && Mode == SimulatorMode.BehavioralSim)
            {
                var ev660 = new RhmiSemanticEvent
                {
                    Layer = "rhmi",
                    Event = "triggerEvent",
                    Handle = MusicRhmiSpine.MusicHandle,
                    EventId = MusicRhmiSpine.EventMultimediaInfo,
                    Name = "multimediaInfo",
                    Claim = "248→660 playlist-related path",
                };
                _emitted.Add(ev660);
            }

            _emitted.Add(new RhmiSemanticEvent
            {
                Layer = "rhmi",
                Event = "playlist_path",
                Handle = MusicRhmiSpine.MusicHandle,
                ActionId = actionId,
                EventId = MusicRhmiSpine.EventMultimediaInfo,
                Claim = "wire_observed; behavioral_effect=apps_toolbar→660; name=INFERENCE",
            });
        }
    }

    public void OnAvCreate(int? handle = null)
    {
        AvHandle = handle ?? AvHandle ?? 1;
        if (Av is AvControlState.Idle or AvControlState.Stopped)
        {
            Av = AvControlState.Created;
        }

        Emit("av", "av_create", handle: AvHandle, claim: "FIELD");
    }

    public void OnAvRequestConnection(bool deny = false)
    {
        if (deny)
        {
            DenyAvConnection();
            return;
        }

        Av = AvControlState.ConnectionRequested;
        Emit("av", "av_requestConnection", handle: AvHandle, claim: "FIELD");

        // HU behavioural grant (Field order). Wire may still VOID-ack requestConnection.
        OnAvConnectionGranted(AvHandle);
    }

    public void OnAvConnectionGranted(int? handle = null)
    {
        if (Av == AvControlState.ConnectionDenied)
        {
            return;
        }

        AvHandle = handle ?? AvHandle ?? 1;
        Av = AvControlState.Connected;
        if (Phase is MusicSessionPhase.MusicEntry
            or MusicSessionPhase.MusicDataReady
            or MusicSessionPhase.PlayRequested)
        {
            Phase = MusicSessionPhase.AvConnected;
        }

        Emit("av", "av_connectionGranted", handle: AvHandle, claim: "FIELD");
    }

    /// <summary>Valid negative AV path.</summary>
    public void DenyAvConnection()
    {
        Av = AvControlState.ConnectionDenied;
        Phase = MusicSessionPhase.AvConnectionDenied;
        Emit("av", "av_connectionDenied", handle: AvHandle, claim: "NEGATIVE");
    }

    /// <summary>
    /// Control-plane PLAY observation — never sets audio to Observed.
    /// </summary>
    public void OnAvPlayerStateChanged(string stateName)
    {
        PlayerStateObserved = true;
        var play = stateName.Contains("PLAY", StringComparison.OrdinalIgnoreCase);
        if (play)
        {
            Music.EtchPlayObserved = true;
            Av = AvControlState.PlayingUnknown;
            Phase = MusicSessionPhase.PlayRequested;
            Emit("av", "av_playerStateChanged", name: stateName, handle: AvHandle, claim: "FIELD");
            // Explicit audio boundary — UNKNOWN unless dual-plane later.
            if (Audio == AudioPlaneStatus.Unknown)
            {
                Phase = MusicSessionPhase.AudioUnknown;
                Emit("audio", "audio_transport", claim: "UNKNOWN");
            }
        }
        else
        {
            Av = AvControlState.Stopped;
            Emit("av", "av_playerStateChanged", name: stateName, handle: AvHandle, claim: "FIELD");
        }
    }

    public void MarkAudioObserved()
    {
        Audio = AudioPlaneStatus.Observed;
        Emit("audio", "audio_transport", claim: "OBSERVED");
    }

    public void MarkAudioNotObserved()
    {
        Audio = AudioPlaneStatus.NotObserved;
        if (Phase is MusicSessionPhase.PlayRequested or MusicSessionPhase.AudioUnknown
            or MusicSessionPhase.AvConnected)
        {
            Phase = MusicSessionPhase.AudioUnknown;
        }

        Emit("audio", "audio_transport", claim: "NOT_OBSERVED");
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

    /// <summary>Full Music E2E contract through AUDIO_TRANSPORT_UNKNOWN (no audio claim).</summary>
    public bool MatchesMusicE2eContract() =>
        MatchesB3MinimalSpine()
        && MusicEntryTriggered
        && AvSetupFollows
        && Av is AvControlState.PlayingUnknown or AvControlState.Connected
        && PlayerStateObserved
        && Audio is AudioPlaneStatus.Unknown or AudioPlaneStatus.NotObserved
        && Phase is MusicSessionPhase.AudioUnknown or MusicSessionPhase.PlayRequested;

    private void MaybeAdvanceRhmiReady()
    {
        if (CapsSeen && MusicHandleCreated
            && Phase is MusicSessionPhase.Authenticated or MusicSessionPhase.Idle)
        {
            Phase = MusicSessionPhase.RhmiReady;
        }
        else if (CapsSeen && Phase == MusicSessionPhase.Authenticated)
        {
            Phase = MusicSessionPhase.RhmiReady;
        }
    }

    private void MaybeMarkMusicDataReady()
    {
        if (!Music.HasMinimalNowPlayingSpine())
        {
            return;
        }

        if (Phase is MusicSessionPhase.MusicInitialized
            or MusicSessionPhase.MusicCreated
            or MusicSessionPhase.RhmiReady
            or MusicSessionPhase.Authenticated)
        {
            Phase = MusicSessionPhase.MusicDataReady;
        }
    }

    private void ApplyAudioClaim(string? claim)
    {
        if (string.IsNullOrWhiteSpace(claim))
        {
            Audio = AudioPlaneStatus.Unknown;
            return;
        }

        if (claim.Contains("NOT", StringComparison.OrdinalIgnoreCase))
        {
            MarkAudioNotObserved();
            return;
        }

        if (claim.Contains("OBSERVED", StringComparison.OrdinalIgnoreCase)
            && !claim.Contains("NOT", StringComparison.OrdinalIgnoreCase)
            && !claim.Contains("UNKNOWN", StringComparison.OrdinalIgnoreCase))
        {
            MarkAudioObserved();
            return;
        }

        Audio = AudioPlaneStatus.Unknown;
        if (Phase is MusicSessionPhase.PlayRequested or MusicSessionPhase.AvConnected)
        {
            Phase = MusicSessionPhase.AudioUnknown;
        }
    }

    private void Emit(
        string layer,
        string eventName,
        int? handle = null,
        string? name = null,
        string? claim = null)
    {
        _emitted.Add(new RhmiSemanticEvent
        {
            Layer = layer,
            Event = eventName,
            Handle = handle,
            Name = name,
            Claim = claim,
        });
    }
}
