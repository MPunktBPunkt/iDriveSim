using iDriveSim.Bcl;
using iDriveSim.Bcl.Etch;
using iDriveSim.Hosting;
using static iDriveSim.Bcl.Etch.EtchCodec;
using static iDriveSim.Bcl.Etch.EtchHashes;

namespace iDriveSim.Parity.Tests;

public class SessionDiagnosticsTests
{
    private static Step Call(string method, int? handle = null) => new(method, "PHONE_TO_HU", handle);

    [Fact]
    public void Registration_and_start_continue_after_resource_rejection()
    {
        var stub = StubFactory.Create(HuProfile.Field with { CertPolicy = F20SasCertPolicyOptions.Policy.Off });
        var phone = new PhoneRequestDriver(stub);
        phone.Run([Call("sas_certificate"), Call("sas_login"), Call("am_create"), Call("rhmi_create"),
            Call("am_addAppEventHandler", 1), Call("am_registerApp", 1), Call("rhmi_setResource", 21),
            Call("am_registerApp", 1), Call("cds_create"),
            new("cds_getPropertyAsync", "PHONE_TO_HU", 6, "vehicle.language")]);
        var state = stub.TunnelDiagnostics();
        Assert.Equal(new SessionDiagnostics("CONNECTED", "NOT_APPLICABLE", "READY", "AUTHENTICATED",
            "REGISTERED", "RESOURCE_REJECTED", "ACTIVE", "NOT_APPLICABLE", "F20-RHMI-003"), state);
        Assert.Single(phone.Run([new("am_onAppEvent")]));
        Assert.Equal("START_SENT", stub.TunnelDiagnostics().Am);
        phone.Run([Call("rhmi_create")]);
        Assert.Equal("ALREADY_CONNECTED", stub.TunnelDiagnostics().Rhmi);
        phone.Run([Call("rhmi_initialize", 21)]);
        Assert.Equal("INITIALIZE_ERROR_204", stub.TunnelDiagnostics().Rhmi);
        Assert.Equal("START_SENT", stub.TunnelDiagnostics().Am);
        phone.Run([Call("sas_logout")]);
        Assert.Equal("IDLE", stub.TunnelDiagnostics().Authentication);
        Assert.Equal("IDLE", stub.TunnelDiagnostics().Cds);
        Assert.Equal("IDLE", stub.TunnelDiagnostics().Am);
    }

    [Fact]
    public void Watchdog_and_multiplexed_channels_have_independent_lifetimes()
    {
        var hu = new BclSessionHandler(etchStub: new(fieldProfile: true, requireAuthenticatedEtch: false));
        var encoder = new BclEncoder();
        hu.Ingest(encoder.Encode(BclCommand.Data, 11, BclDestinations.Watchdog, [1]));
        Assert.Equal("ACTIVE", hu.Diagnostics!.Watchdog);
        Assert.Equal("IDLE", hu.Diagnostics.Etch);
        hu.Ingest(encoder.Encode(BclCommand.Data, 12, BclDestinations.Etch, EncodeTopStruct(AmCreate, [])));
        hu.Ingest(encoder.Encode(BclCommand.Data, 13, BclDestinations.Etch, EncodeTopStruct(RhmiCheckResource,
            [(EtchHashes.Hash, EncodeBytes(Convert.FromHexString(MusicRhmiSpine.DescriptionMd5Hex)))])));
        Assert.Equal("F20-RHMI-002", hu.Diagnostics.ResourceClaim);
        hu.Ingest(encoder.Encode(BclCommand.Close, 13, BclDestinations.Etch, []));
        Assert.Equal("CACHE_HIT", hu.BeforeEtchClose!.Rhmi);
        Assert.Equal("IDLE", hu.Diagnostics.Rhmi);
        Assert.Equal("CREATED", hu.Diagnostics.Am);
        Assert.Equal("READY", hu.Diagnostics.Etch);
        hu.Ingest(encoder.Encode(BclCommand.Close, 11, BclDestinations.Watchdog, []));
        Assert.Equal("CLOSED", hu.Diagnostics.Watchdog);
        Assert.Equal("READY", hu.Diagnostics.Bcl);
    }

    [Fact]
    public async Task Tunnel_returns_last_state_before_cleanup_even_on_rejected_login()
    {
        var stub = new EtchSasStub(verifyMode: SasVerifyMode.Strict, fieldProfile: true);
        using var input = new MemoryStream(EncodeTopStruct(SasLogin, []));
        var state = await TcpEtchTunnelConnection.RunAsync(input, 10, stub);
        Assert.Equal("EOF", state.EndReason);
        Assert.Equal("DISCONNECTED", state.Transport);
        Assert.Equal("LOGIN_REJECTED", state.Authentication);
        Assert.Equal("READY", state.Etch);
        Assert.Equal("CLOSED", stub.TunnelDiagnostics().Etch);
        Assert.Equal("IDLE", new EtchSasStub().TunnelDiagnostics().Etch);
    }
}
