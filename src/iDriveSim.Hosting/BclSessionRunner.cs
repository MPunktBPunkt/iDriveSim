using iDriveSim.Bcl;
using iDriveSim.Bcl.Etch;
using iDriveSim.Core.Events;
using iDriveSim.Core.Logging;
using iDriveSim.Core.Session;
using iDriveSim.Core.State;
using iDriveSim.Hosting.Tracing;
using iDriveSim.Transport.Abstractions;

namespace iDriveSim.Hosting;

public sealed class BclSessionRunnerOptions
{
    public TimeSpan ReadyTimeout { get; set; } = TimeSpan.FromSeconds(30);
    public int ReadBufferSize { get; set; } = 8192;
    public bool StopWhenActive { get; set; } = true;
    /// <summary>Do not use the historical B3 handle assignment for live phone data.</summary>
    public bool RequireMusicRegistration { get; set; }
    public TimeSpan? ActiveIdleNotice { get; set; }
    public Action<BclSessionHandler>? OnActiveIdle { get; set; }
    /// <summary>Lab default AcceptAny; Observe logs RSA-VERIFY; Strict rejects INVALID.</summary>
    public SasVerifyMode SasVerifyMode { get; set; } = SasVerifyMode.AcceptAny;
    /// <summary>Fixed 16-byte SAS challenge; null uses <see cref="SasChallengeOptions"/> env or random.</summary>
    public byte[]? SasChallenge { get; set; }
    /// <summary>Default Field B3 caps (~5306 B); set LabStub to reproduce AAIdrive re-login storm.</summary>
    public RhmiCapabilitiesSource CapabilitiesSource { get; set; } = RhmiCapabilitiesSource.FieldB3;
    /// <summary>Optional CDS profile JSON; null uses <see cref="FieldCdsProfile.OverridePath"/> or embedded F20 default.</summary>
    public string? CdsProfilePath { get; set; }
    /// <summary>Reject Etch on 4004 until peer HANDSHAKE and OPEN 4004 (F20/iDriveLab training).</summary>
    public bool RequirePeerBclEtch { get; set; }
    /// <summary>B3 Music NP spine (layout seed, AV grant, bootstrap). Default from <see cref="F20MusicSpineOptions"/>.</summary>
    public bool? F20MusicSpine { get; set; }
    /// <summary>Optional multi-file JSONL event log (category → *.jsonl).</summary>
    public SessionEventLog? EventLog { get; set; }
    /// <summary>Invoked after each ingest when Etch stub is present (live HU projection).</summary>
    public Action<BclSessionHandler>? OnProgress { get; set; }
    /// <summary>Invoked once when BCL becomes Active.</summary>
    public Action<BclSessionHandler>? OnBclActive { get; set; }
}

public sealed class BclSessionRunnerResult
{
    public required string SessionId { get; init; }
    public required HuState FinalHuState { get; init; }
    public required BclSessionState BclState { get; init; }
    public required SessionPhase SessionPhase { get; init; }
    public required int BytesIn { get; init; }
    public required int BytesOut { get; init; }
    public required int FramesReceived { get; init; }
    public required int OutboundChunks { get; init; }
    public BclHandshakePayload? PeerHandshake { get; init; }
    public string? Error { get; init; }
    public required IReadOnlyList<TraceEvent> Traces { get; init; }
    public SessionDiagnostics? Diagnostics { get; init; }
    public SessionDiagnostics? BeforeEtchClose { get; init; }
}

/// <summary>
/// Drives HU-side BCL over any duplex <see cref="ITransportConnection"/> (in-memory, TCP bridge, BlueZ).
/// </summary>
public sealed class BclSessionRunner
{
    private readonly BclSessionRunnerOptions _options;
    private readonly ITraceSink _trace;

    public BclSessionRunner(BclSessionRunnerOptions? options = null, ITraceSink? trace = null)
    {
        _options = options ?? new BclSessionRunnerOptions();
        _trace = trace ?? new InMemoryTraceSink();
    }

    public async Task<BclSessionRunnerResult> RunAsync(
        ITransportConnection connection,
        string transportName,
        CancellationToken cancellationToken = default)
    {
        var sessions = new SessionManager();
        var session = sessions.Create();
        session.MarkConnecting(transportName);

        var sm = new HuStateMachine();
        sm.Reset("runner");
        sm.Publish(new BluetoothBecameDiscoverable(DateTimeOffset.UtcNow, session.Id, "runner"));

        var profile = HuProfile.Resolve(_options);
        var etchStub = StubFactory.Create(profile);
        var hu = new BclSessionHandler(
            BclHandshakePayload.F20Measured(),
            requirePeerBclEtch: _options.RequirePeerBclEtch,
            etchStub: etchStub);
        var eventLog = _options.EventLog;
        eventLog?.WriteMeta(new
        {
            Transport = transportName,
            SessionId = session.Id,
            Profile = profile.Name,
            Evidence = profile.Sources,
            SasVerifyMode = etchStub.VerifyMode.ToString(),
            CapabilitiesSource = etchStub.CapabilitiesSource.ToString(),
            CapabilitiesCount = etchStub.ActiveCapabilities.Count,
            CdsProfilePath = profile.IsField ? "embedded:f20-tunnel-20261216" : profile.CdsPath,
            CdsValuesCount = etchStub.CdsValues.Count,
            RequirePeerBclEtch = _options.RequirePeerBclEtch,
            F20MusicSpine = profile.MusicSpine,
            F20SasCertPolicy = profile.CertPolicy.ToString(),
            EtchRequireSas = profile.RequireLogin,
            F20SasBlockRelogin = profile.BlockRelogin,
            F20SasRateLimit = profile.RateLimit,
            StopWhenActive = _options.StopWhenActive,
            ReadyTimeoutSec = _options.ReadyTimeout.TotalSeconds,
        });

        var collect = new InMemoryTraceSink();
        var sink = eventLog is null
            ? (ITraceSink)new CompositeTraceSink(_trace, collect)
            : new CompositeTraceSink(_trace, collect, eventLog);

        void T(string category, TraceDirection dir, string message, byte[]? data = null)
        {
            sink.Write(new TraceEvent(
                DateTimeOffset.UtcNow,
                category,
                dir,
                message,
                session.Id,
                data is null || profile.IsField ? null : Convert.ToHexString(data.AsSpan(0, Math.Min(data.Length, 32)))));
        }

        void EmitSas(string eventName)
        {
            if (eventLog is null || hu.Etch is null)
            {
                return;
            }

            var snap = hu.Etch.EvidenceSnapshot();
            eventLog.Emit("sas", profile.IsField ? "auth_state" : eventName, new Dictionary<string, object?>
            {
                ["session"] = session.Id,
                ["verify_mode"] = hu.Etch.VerifyMode.ToString(),
                ["auth"] = snap.AuthState.ToString(),
                ["sig_len"] = snap.LoginSigLen,
                ["serial_u32"] = profile.IsField ? null : snap.EffectiveSerialU32,
                ["pad_source"] = snap.PadU32Source,
                ["verify"] = snap.VerifyVerdict,
                ["rsa_ok"] = snap.RsaVerifyOk,
                ["signer"] = profile.IsField ? null : snap.SignerSubject,
                ["last_event"] = profile.IsField ? null : snap.LastEvent,
                ["certs"] = hu.Etch.CertsSeen,
                ["logins"] = hu.Etch.LoginsSeen,
            });
        }

        T("session", TraceDirection.Internal, $"transport={transportName} waiting for peer bytes sas={_options.SasVerifyMode}");
        eventLog?.Emit("session", "session_start", new Dictionary<string, object?>
        {
            ["session"] = session.Id,
            ["transport"] = transportName,
            ["verify_mode"] = profile.Verify.ToString(),
            ["profile"] = profile.Name,
        });

        session.MarkNegotiating();
        sm.Publish(new BluetoothPeerConnected(DateTimeOffset.UtcNow, session.Id, "runner"));
        sm.Publish(new SessionNegotiationStarted(DateTimeOffset.UtcNow, session.Id, "runner"));

        var buffer = new byte[_options.ReadBufferSize];
        var bytesIn = 0;
        var bytesOut = 0;
        var outboundChunks = 0;
        string? error = null;
        var endReason = "EOF";

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(_options.ReadyTimeout);
        using var wakeCts = CancellationTokenSource.CreateLinkedTokenSource(timeoutCts.Token);
        Task<int>? readTask = null;
        Task? outboundTask = null;
        using var timer = etchStub.CreateCdsTimer();
        Task<bool>? tick = null;
        long? idleSince = null;
        var idleNotified = false;

        try
        {
            while (!timeoutCts.IsCancellationRequested)
            {
                readTask ??= connection.ReadAsync(buffer, timeoutCts.Token).AsTask();
                outboundTask ??= hu.WaitOutboundAsync(wakeCts.Token);
                tick ??= timer?.WaitForNextTickAsync(wakeCts.Token).AsTask();
                var gate = tick is null ? Task.WhenAny(readTask, outboundTask)
                    : Task.WhenAny(readTask, outboundTask, tick);
                if (!readTask.IsCompleted && !idleNotified && hu.State == BclSessionState.Active
                    && _options.ActiveIdleNotice is { } idle)
                {
                    // The relay can stay open after RFCOMM closes. Expire preview data,
                    // but do not cancel the underlying read or disconnect a quiet phone.
                    // A queued skip completes the same wait without waiting for the next phone frame.
                    // Local CDS ticks do not count as activity from the phone.
                    idleSince ??= System.Diagnostics.Stopwatch.GetTimestamp();
                    var remaining = idle - System.Diagnostics.Stopwatch.GetElapsedTime(idleSince.Value);
                    try
                    {
                        await gate.WaitAsync(remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero,
                            timeoutCts.Token).ConfigureAwait(false);
                    }
                    catch (TimeoutException) when (!readTask.IsFaulted)
                    {
                        idleNotified = true;
                        if (!readTask.IsCompleted) _options.OnActiveIdle?.Invoke(hu);
                        await gate.ConfigureAwait(false);
                    }
                }
                else
                {
                    await gate.WaitAsync(timeoutCts.Token).ConfigureAwait(false);
                }

                var readDone = readTask.IsCompleted;
                if (outboundTask.IsCompleted)
                {
                    await outboundTask.ConfigureAwait(false);
                    outboundTask = null;
                }

                var n = 0;
                if (readDone)
                {
                    idleSince = null;
                    idleNotified = false;
                    n = await readTask.ConfigureAwait(false);
                    readTask = null;
                    if (n == 0)
                    {
                        T("transport", TraceDirection.Internal, "EOF from peer");
                        break;
                    }

                    bytesIn += n;
                var slice = buffer.AsSpan(0, n).ToArray();
                T("bcl", TraceDirection.In, $"rx {n} bytes", slice);

                var knockBefore = hu.KnockEnvelopesSeen;
                var initsBefore = hu.SessionInitsSeen;
                var etchBefore = hu.EtchRepliesSent;
                var sasEventBefore = hu.Etch?.LastEvent;
                var sasAuthBefore = hu.Etch?.AuthState;
                var frames = hu.Ingest(slice);
                var transportEvent = !profile.IsField ? hu.LastTransportEvent
                    : hu.EtchRepliesSent > etchBefore ? "etch_reply" : "bcl_ingest";
                if (hu.KnockEnvelopesSeen > knockBefore)
                {
                    T("transport", TraceDirection.Internal,
                        $"knock_envelope_rx n={hu.KnockEnvelopesSeen - knockBefore} (no HS — Dummy semantics)");
                }

                if (hu.Etch is { } etchNow &&
                    (etchNow.LastEvent != sasEventBefore || etchNow.AuthState != sasAuthBefore))
                {
                    EmitSas(etchNow.LastEvent);
                }

                if (hu.EtchRepliesSent > etchBefore)
                {
                    var etch = hu.Etch;
                    var sas = etch is null ? "" :
                        $" auth={etch.AuthState}" +
                        (etch.LoginSigLen is int sigLen ? $" sig_len={sigLen}" : "") +
                        (etch.LastVerify is { } verify ? $" verify={verify.Verdict}" : "");
                    var appHints = !profile.IsField && etch?.LastAppHintStrings is { Count: > 0 } hints
                        ? $" app_hints={string.Join(',', hints)}"
                        : "";
                    T("etch", TraceDirection.Out,
                        $"etch_tx Δ={hu.EtchRepliesSent - etchBefore} event={transportEvent} " +
                        $"cert={etch?.CertsSeen ?? 0} challenge={etch?.ChallengesSent ?? 0} " +
                        $"login={etch?.LoginsSeen ?? 0} caps={etch?.CapsSent ?? 0} " +
                        $"handles={etch?.HandlesCreated ?? 0} void={etch?.VoidAcksSent ?? 0} " +
                        $"am_create={etch?.AmCreateSeen ?? 0} am_reg={etch?.AmRegisterAppSeen ?? 0} " +
                        $"setData={etch?.RhmiSetDataSeen ?? 0} unhandled={etch?.UnhandledSeen ?? 0} " +
                        $"cds={etch?.CdsEventsSent ?? 0}{sas}{appHints}");
                    eventLog?.Emit("etch", transportEvent, new Dictionary<string, object?>
                    {
                        ["session"] = session.Id,
                        ["delta"] = hu.EtchRepliesSent - etchBefore,
                        ["cert"] = etch?.CertsSeen ?? 0,
                        ["challenge"] = etch?.ChallengesSent ?? 0,
                        ["login"] = etch?.LoginsSeen ?? 0,
                        ["caps"] = etch?.CapsSent ?? 0,
                        ["handles"] = etch?.HandlesCreated ?? 0,
                        ["void"] = etch?.VoidAcksSent ?? 0,
                        ["am_create"] = etch?.AmCreateSeen ?? 0,
                        ["am_registerApp"] = etch?.AmRegisterAppSeen ?? 0,
                        ["rhmi_setData"] = etch?.RhmiSetDataSeen ?? 0,
                        ["unhandled"] = etch?.UnhandledSeen ?? 0,
                        ["unhandled_hashes"] = etch?.UnhandledTypeHashes is { Count: > 0 } uh
                            ? string.Join(',', uh.Select(kv => $"{kv.Key}:{kv.Value}"))
                            : null,
                        ["app_hints"] = !profile.IsField && etch?.LastAppHintStrings is { Count: > 0 } h
                            ? string.Join(',', h)
                            : null,
                        ["cds"] = etch?.CdsEventsSent ?? 0,
                        ["auth"] = etch?.AuthState.ToString(),
                        ["verify"] = etch?.LastVerify?.Verdict,
                    });
                }

                if (hu.SessionInitsSeen > initsBefore)
                {
                    T("transport", TraceDirection.Internal,
                        $"session_init n={hu.SessionInitsSeen - initsBefore} → handshake_sent");
                }

                foreach (var frame in frames)
                {
                    var dest = frame.DestLabel is null ? $"{frame.Dest}" : $"{frame.Dest}/{frame.DestLabel}";
                    T("bcl", TraceDirection.In,
                        $"frame {frame.CommandName} len={frame.Length} src={frame.Src} dest={dest}");
                }

                if (!string.IsNullOrEmpty(hu.LastTransportEvent))
                {
                    T("transport", TraceDirection.Internal,
                        $"state={hu.State} event={transportEvent} wd_echo={hu.WatchdogEchoes}");
                }
                }

                if (tick is { IsCompletedSuccessfully: true })
                {
                    hu.QueueCdsTick();
                    tick = null;
                }

                var echoDelay = profile.Timing.EchoDelay;
                var outgoing = hu.DrainOutbound();
                foreach (var chunk in outgoing)
                {
                    if (echoDelay > TimeSpan.Zero && chunk.Length >= BclConstants.HeaderSize
                        && System.Buffers.Binary.BinaryPrimitives.ReadUInt16BigEndian(chunk) == (ushort)BclCommand.Data
                        && System.Buffers.Binary.BinaryPrimitives.ReadUInt16BigEndian(chunk.AsSpan(2)) == BclDestinations.Watchdog)
                    {
                        await Task.Delay(echoDelay, timeoutCts.Token).ConfigureAwait(false);
                        echoDelay = TimeSpan.Zero;
                    }
                    outboundChunks++;
                    bytesOut += chunk.Length;
                    T("bcl", TraceDirection.Out, $"tx {chunk.Length} bytes", chunk);
                    await connection.WriteAsync(chunk, timeoutCts.Token).ConfigureAwait(false);
                }

                if (readDone || outgoing.Count != 0 || profile.ReplaySession == null)
                    _options.OnProgress?.Invoke(hu);

                if (hu.State == BclSessionState.Active)
                {
                    if (session.Phase != SessionPhase.Ready)
                    {
                        session.MarkReady();
                        sm.Publish(new BclSessionReady(DateTimeOffset.UtcNow, session.Id, "runner"));
                        T("session", TraceDirection.Internal, "BCL active");
                        eventLog?.Emit("session", "bcl_active", new Dictionary<string, object?>
                        {
                            ["session"] = session.Id,
                            ["auth"] = hu.Etch?.AuthState.ToString(),
                            ["verify_mode"] = hu.Etch?.VerifyMode.ToString(),
                        });
                        _options.OnBclActive?.Invoke(hu);
                        // Drop the startup deadline; the idle notice is only for the preview.
                        if (!_options.StopWhenActive)
                        {
                            timeoutCts.CancelAfter(Timeout.InfiniteTimeSpan);
                        }
                    }

                    if (_options.StopWhenActive)
                    {
                        endReason = "READY_STOP";
                        break;
                    }
                }

                if (hu.State == BclSessionState.Faulted)
                {
                    error = "BCL session faulted";
                    endReason = "BCL_FAULT";
                    session.MarkClosed(error);
                    sm.Publish(new ErrorOccurred(DateTimeOffset.UtcNow, session.Id, "runner", error));
                    break;
                }
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            endReason = "TIMEOUT";
            error = $"timeout after {_options.ReadyTimeout.TotalSeconds:0}s (state={hu.State})";
            T("session", TraceDirection.Internal, error);
            session.MarkClosed(error);
        }
        catch (Exception ex)
        {
            endReason = ex is IOException ? "IO_ERROR" : "ERROR";
            error = profile.IsField ? ex.GetType().Name : ex.Message;
            T("session", TraceDirection.Internal, "error: " + error);
            session.MarkClosed(error);
            sm.Publish(new ErrorOccurred(DateTimeOffset.UtcNow, session.Id, "runner", error));
        }

        wakeCts.Cancel();
        ForgetPending(outboundTask);
        ForgetPending(readTask);

        if (timeoutCts.IsCancellationRequested && endReason == "EOF") endReason = "TIMEOUT";
        var diagnostics = hu.Diagnostics!.End(cancellationToken.IsCancellationRequested ? "CANCELLED" : endReason);
        T("session", TraceDirection.Internal, diagnostics.ToString());
        eventLog?.Emit("session", "session_end", new Dictionary<string, object?>
        {
            ["session"] = session.Id,
            ["diagnostics"] = diagnostics,
            ["before_etch_close"] = hu.BeforeEtchClose,
            ["bcl_state"] = hu.State.ToString(),
            ["hu_state"] = sm.Current.ToString(),
            ["bytes_in"] = bytesIn,
            ["bytes_out"] = bytesOut,
            ["frames"] = hu.FramesReceived,
            ["error"] = error,
            ["auth"] = hu.Etch?.AuthState.ToString(),
            ["verify"] = hu.Etch?.LastVerify?.Verdict,
            ["verify_mode"] = hu.Etch?.VerifyMode.ToString(),
            ["log_dir"] = eventLog.Directory,
        });

        return new BclSessionRunnerResult
        {
            SessionId = session.Id,
            Diagnostics = diagnostics,
            BeforeEtchClose = hu.BeforeEtchClose,
            FinalHuState = sm.Current,
            BclState = hu.State,
            SessionPhase = session.Phase,
            BytesIn = bytesIn,
            BytesOut = bytesOut,
            FramesReceived = hu.FramesReceived,
            OutboundChunks = outboundChunks,
            PeerHandshake = hu.PeerHandshake,
            Error = error,
            Traces = collect.Events
        };
    }

    private static void ForgetPending(Task? task)
    {
        if (task is null)
        {
            return;
        }

        if (task.IsCompleted)
        {
            _ = task.Exception;
            return;
        }

        _ = task.ContinueWith(
            t => { _ = t.Exception; },
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously | TaskContinuationOptions.OnlyOnFaulted,
            TaskScheduler.Default);
    }
}
