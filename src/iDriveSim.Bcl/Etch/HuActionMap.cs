using System.Xml.Linq;

namespace iDriveSim.Bcl.Etch;

/// <summary>
/// RHMI DESCRIPTION action wiring: press vs mark (select), combinedAction resolution.
/// Built from the shared AAIdrive multimedia layout XML.
/// </summary>
public sealed class HuActionMap
{
    private readonly Dictionary<int, CombinedAction> _combined = [];
    private readonly Dictionary<int, ComponentActions> _byComponent = [];

    public static HuActionMap LoadMusicLayout() => Load(MusicLayoutSeed.ReadXml() ?? "");

    public static HuActionMap Load(string xml)
    {
        var map = new HuActionMap();
        if (string.IsNullOrWhiteSpace(xml))
        {
            return map;
        }

        XDocument doc;
        try
        {
            doc = XDocument.Parse(xml, LoadOptions.None);
        }
        catch (System.Xml.XmlException)
        {
            return map;
        }

        foreach (var node in doc.Descendants().Where(element => element.Name.LocalName == "combinedAction"))
        {
            if (!int.TryParse(node.Attribute("id")?.Value, out var id))
            {
                continue;
            }

            int? ra = null;
            int? targetModel = null;
            var actions = node.Elements().FirstOrDefault(element => element.Name.LocalName == "actions");
            if (actions is not null)
            {
                foreach (var child in actions.Elements())
                {
                    if (child.Name.LocalName == "raAction"
                        && int.TryParse(child.Attribute("id")?.Value, out var raId))
                    {
                        ra = raId;
                    }
                    else if (child.Name.LocalName == "hmiAction"
                        && int.TryParse(child.Attribute("targetModel")?.Value, out var tm))
                    {
                        targetModel = tm;
                    }
                }
            }

            if (ra is int press)
            {
                map._combined[id] = new CombinedAction(press, targetModel);
            }
        }

        foreach (var node in doc.Descendants())
        {
            if (node.Name.LocalName is not ("button" or "list" or "entryButton" or "label" or "checkbox" or "input"))
            {
                continue;
            }

            if (!int.TryParse(node.Attribute("id")?.Value, out var componentId))
            {
                continue;
            }

            var descriptorAction = AttrInt(node, "action");
            var selectAction = AttrInt(node, "selectAction");
            var pressWire = ResolvePressWire(map._combined, descriptorAction, node.Name.LocalName);
            var selectWire = selectAction;
            if (selectWire is null && descriptorAction is int desc && map._combined.ContainsKey(desc))
            {
                // Lists without explicit selectAction still mark via DESCRIPTION select paths elsewhere.
            }

            if (pressWire is null && selectWire is null)
            {
                continue;
            }

            int? targetModel = descriptorAction is int d && map._combined.TryGetValue(d, out var combo)
                ? combo.TargetModelId
                : null;
            map._byComponent[componentId] = new ComponentActions(
                componentId,
                descriptorAction,
                pressWire,
                selectWire,
                targetModel);
        }

        return map;
    }

    public bool TryGet(int componentId, out ComponentActions actions) =>
        _byComponent.TryGetValue(componentId, out actions!);

    public IReadOnlyDictionary<int, ComponentActions> Components => _byComponent;

    internal IReadOnlyDictionary<int, CombinedAction> CombinedLookup() => _combined;

    internal static int? ResolvePressWire(
        IReadOnlyDictionary<int, CombinedAction> combined,
        int? descriptorAction,
        string kind)
    {
        if (descriptorAction is int desc)
        {
            if (combined.TryGetValue(desc, out var ca))
            {
                return ca.PressWireActionId;
            }

            if (desc == MusicRhmiSpine.ActionEntryCombinedDescriptor)
            {
                return MusicRhmiSpine.ActionCombined;
            }

            // Raw wire id on component (rare).
            return desc;
        }

        if (string.Equals(kind, "entryButton", StringComparison.Ordinal))
        {
            return MusicRhmiSpine.ActionCombined;
        }

        return null;
    }

    public IReadOnlyList<HuActionMapExportRow> ExportRows()
    {
        var rows = new List<HuActionMapExportRow>();
        foreach (var (_, entry) in _byComponent.OrderBy(static pair => pair.Key))
        {
            rows.Add(new HuActionMapExportRow(
                entry.ComponentId,
                entry.DescriptorActionId,
                entry.PressWireActionId,
                entry.TargetModelId,
                entry.SelectWireActionId));
        }

        return rows;
    }

    private static int? AttrInt(XElement element, string name) =>
        int.TryParse(element.Attribute(name)?.Value, out var value) && value != 0 ? value : null;

    public sealed record CombinedAction(int PressWireActionId, int? TargetModelId);

    public sealed record ComponentActions(
        int ComponentId,
        int? DescriptorActionId,
        int? PressWireActionId,
        int? SelectWireActionId,
        int? TargetModelId)
    {
        public int? WireFor(bool press) => press ? PressWireActionId : SelectWireActionId;
    }

    public sealed record HuActionMapExportRow(
        int ComponentId,
        int? DescriptorActionId,
        int? PressWireActionId,
        int? TargetModelId,
        int? SelectWireActionId);
}