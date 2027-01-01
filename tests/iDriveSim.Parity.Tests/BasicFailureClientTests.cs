using iDriveSim.Bcl.Etch;
using static iDriveSim.Bcl.Etch.EtchCodec;
using static iDriveSim.Bcl.Etch.EtchHashes;

namespace iDriveSim.Parity.Tests;

/// <summary>M2 — minimal stubs that must diverge under <c>f20-field</c>.</summary>
[Collection("profile environment")]
public class BasicFailureClientTests
{
    private static EtchSasStub Field() => new(fieldProfile: true, requireAuthenticatedEtch: false);

    [Fact]
    public void F3_string_navigation_target_is_flagged_in_strict_mode()
    {
        var session = new HuRhmiSession(21) { StringNavigation = HuRhmiSession.StringNavigationMode.Reject };
        var nav = session.TryNavigateAfterAck(329, success: true, targetModelId: 331, targetValue: "331");
        Assert.False(nav.Accepted);
        Assert.Contains("TYPE_MISMATCH", nav.Reason ?? "");
    }

    [Fact]
    public void F20_press_toolbar_sends_ra_press_not_select_mark()
    {
        Assert.True(MusicRhmiSpine.Actions.TryGet(644, out var row));
        Assert.Equal(198, row.PressWireActionId);
        Assert.Equal(238, row.SelectWireActionId);
    }
}