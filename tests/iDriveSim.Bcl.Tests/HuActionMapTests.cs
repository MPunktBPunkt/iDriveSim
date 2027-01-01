using FluentAssertions;
using iDriveSim.Bcl.Etch;

namespace iDriveSim.Bcl.Tests;

public class HuActionMapTests
{
    public static TheoryData<int, int, int, int?, int?> B2CombinedButtons => new()
    {
        { 644, 197, 198, 238, 168 },
        { 645, 200, 201, 239, 172 },
        { 646, 203, 204, 240, 176 },
        { 647, 206, 207, 241, 180 },
        { 648, 209, 210, 242, 184 },
        { 649, 212, 213, 243, 188 },
        { 60, 256, 257, 272, 259 },
        { 70, 277, 277, 278, null },
        { 82, 299, 300, 315, 302 },
        { 84, 303, 304, 316, 302 },
        { 94, 328, 329, 334, 331 },
    };

    private static HuActionMap Map => MusicRhmiSpine.Actions;

    [Theory]
    [MemberData(nameof(B2CombinedButtons))]
    public void Music_layout_resolves_press_select_and_target(
        int componentId,
        int descriptorAction,
        int pressWire,
        int? selectWire,
        int? targetModel)
    {
        Map.TryGet(componentId, out var row).Should().BeTrue();
        row.DescriptorActionId.Should().Be(descriptorAction);
        row.PressWireActionId.Should().Be(pressWire);
        row.SelectWireActionId.Should().Be(selectWire);
        row.TargetModelId.Should().Be(targetModel);
    }

    [Fact]
    public void Entry_combined_335_maps_to_wire_336()
    {
        Map.TryGet(145, out var row).Should().BeTrue();
        row.PressWireActionId.Should().Be(MusicRhmiSpine.ActionCombined);
    }

    [Fact]
    public void F5_list_60_description_visible_false_until_property_3()
    {
        var xml = MusicLayoutSeed.ReadXml();
        xml.Should().Contain("<list id=\"60\"");
        xml.Should().MatchRegex("list id=\"60\"[\\s\\S]*?<property id=\"3\" value=\"false\"/>");
    }
}