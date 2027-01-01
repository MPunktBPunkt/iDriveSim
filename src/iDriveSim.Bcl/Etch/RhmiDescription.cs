using System.Text;
using System.Xml.Linq;
using iDriveSim.Core.Media;

namespace iDriveSim.Bcl.Etch;

/// <summary>
/// Phone RHMI layout (DESCRIPTION XML) plus the live model values from <c>rhmi_setData</c>.
/// Text ids stay unresolved: TEXTDB is still a cache hit, so a row appears when the phone
/// writes an <c>raDataModel</c> or <c>raListModel</c>.
/// </summary>
public static class RhmiDescription
{
    public const int PropertyEnabled = 1;
    public const int PropertySelectable = 2;
    public const int PropertyVisible = 3;

    private static readonly HashSet<string> StateNames = new(StringComparer.Ordinal)
    {
        "hmiState", "toolbarHmiState", "popupHmiState", "audioHmiState",
        "calendarMonthHmiState", "calendarHmiState"
    };

    private static readonly HashSet<string> RowKinds = new(StringComparer.Ordinal)
    {
        "label", "list", "button", "entryButton", "checkbox", "input"
    };

    public static bool TryExtractXml(ReadOnlySpan<byte> message, out string xml)
    {
        foreach (var field in new[] { EtchHashes.Data, EtchHashes.Value })
        {
            var bytes = EtchCodec.TryExtractBytesField(message, field);
            if (bytes is not null && TrySliceXml(bytes, out xml))
            {
                return true;
            }
        }

        return TrySliceXml(message, out xml);
    }

    public static bool TryParse(string xml, out IReadOnlyList<RhmiParsedApp> apps)
    {
        apps = [];
        if (string.IsNullOrWhiteSpace(xml))
        {
            return false;
        }

        XDocument doc;
        try
        {
            doc = XDocument.Parse(xml, LoadOptions.None);
        }
        catch (System.Xml.XmlException)
        {
            return false;
        }

        var parsed = new List<RhmiParsedApp>();
        foreach (var node in PluginApps(doc))
        {
            var states = ParseStates(node);
            if (states.Count == 0)
            {
                continue;
            }

            parsed.Add(new RhmiParsedApp(
                node.Attribute("id")?.Value ?? node.Attribute("name")?.Value,
                node.Attribute("applicationType")?.Value,
                states));
        }

        if (parsed.Count == 0)
        {
            return false;
        }

        apps = parsed;
        return true;
    }

    private static bool TrySliceXml(ReadOnlySpan<byte> bytes, out string xml)
    {
        xml = "";
        var text = Encoding.UTF8.GetString(bytes);
        var start = text.IndexOf("<pluginApps", StringComparison.Ordinal);
        if (start < 0)
        {
            start = text.IndexOf("<pluginApp", StringComparison.Ordinal);
        }

        if (start < 0)
        {
            return false;
        }

        var end = text.LastIndexOf("</pluginApps>", StringComparison.Ordinal);
        var close = "</pluginApps>".Length;
        if (end < start)
        {
            end = text.LastIndexOf("</pluginApp>", StringComparison.Ordinal);
            close = "</pluginApp>".Length;
        }

        if (end < start)
        {
            return false;
        }

        xml = text[start..(end + close)];
        return true;
    }

    private static IEnumerable<XElement> PluginApps(XDocument doc)
    {
        var root = doc.Root;
        if (root is null)
        {
            yield break;
        }

        if (root.Name.LocalName == "pluginApp")
        {
            yield return root;
            yield break;
        }

        foreach (var node in root.Descendants())
        {
            if (node.Name.LocalName == "pluginApp")
            {
                yield return node;
            }
        }
    }

    private static List<RhmiParsedState> ParseStates(XElement plugin)
    {
        var states = new List<RhmiParsedState>();
        var parent = Child(plugin, "hmiStates");
        var nodes = parent?.Elements() ?? plugin.Elements();
        foreach (var node in nodes)
        {
            if (!StateNames.Contains(node.Name.LocalName))
            {
                continue;
            }

            if (!int.TryParse(node.Attribute("id")?.Value, out var id))
            {
                continue;
            }

            states.Add(new RhmiParsedState(
                id,
                node.Name.LocalName,
                AttrInt(node, "textModel"),
                Flag(node, PropertyVisible),
                ParseComponents(node)));
        }

        return states;
    }

    private static List<RhmiParsedComponent> ParseComponents(XElement state)
    {
        var components = new List<RhmiParsedComponent>();
        foreach (var bucket in new[] { "components", "toolbarComponents", "optionComponents" })
        {
            var parent = Child(state, bucket);
            if (parent is null)
            {
                continue;
            }

            foreach (var node in parent.Elements())
            {
                if (!RowKinds.Contains(node.Name.LocalName))
                {
                    continue;
                }

                if (!int.TryParse(node.Attribute("id")?.Value, out var id))
                {
                    continue;
                }

                components.Add(new RhmiParsedComponent(
                    id,
                    node.Name.LocalName,
                    AttrInt(node, "model"),
                    AttrInt(node, "textModel"),
                    AttrInt(node, "tooltipModel"),
                    AttrInt(node, "action"),
                    AttrInt(node, "selectAction"),
                    bucket == "toolbarComponents",
                    Flag(node, PropertyVisible),
                    Flag(node, PropertySelectable),
                    Flag(node, PropertyEnabled)));
            }
        }

        return components;
    }

    private static XElement? Child(XElement parent, string name) =>
        parent.Elements().FirstOrDefault(element => element.Name.LocalName == name);

    private static int? AttrInt(XElement element, string name) =>
        int.TryParse(element.Attribute(name)?.Value, out var value) && value != 0 ? value : null;

    private static bool? Flag(XElement element, int propertyId)
    {
        var props = Child(element, "properties");
        if (props is null)
        {
            return null;
        }

        foreach (var prop in props.Elements())
        {
            if (prop.Name.LocalName != "property" || AttrInt(prop, "id") != propertyId)
            {
                continue;
            }

            var raw = prop.Attribute("value")?.Value;
            if (raw is null)
            {
                return null;
            }

            if (raw.Equals("true", StringComparison.OrdinalIgnoreCase) || raw == "1")
            {
                return true;
            }

            if (raw.Equals("false", StringComparison.OrdinalIgnoreCase) || raw == "0")
            {
                return false;
            }
        }

        return null;
    }
}

public sealed class RhmiParsedApp
{
    internal RhmiParsedApp(string? name, string? applicationType, IReadOnlyList<RhmiParsedState> states)
    {
        Name = name;
        ApplicationType = applicationType;
        States = states;
    }

    internal string? Name { get; }
    internal string? ApplicationType { get; }
    internal IReadOnlyList<RhmiParsedState> States { get; }
}

public sealed class RhmiParsedState
{
    internal RhmiParsedState(
        int id,
        string kind,
        int? textModel,
        bool? visible,
        IReadOnlyList<RhmiParsedComponent> components)
    {
        Id = id;
        Kind = kind;
        TextModel = textModel;
        Visible = visible;
        Components = components;
    }

    internal int Id { get; }
    internal string Kind { get; }
    internal int? TextModel { get; }
    internal bool? Visible { get; }
    internal IReadOnlyList<RhmiParsedComponent> Components { get; }
}

public sealed class RhmiParsedComponent
{
    internal RhmiParsedComponent(
        int id,
        string kind,
        int? model,
        int? textModel,
        int? tooltipModel,
        int? action,
        int? selectAction,
        bool toolbar,
        bool? visible,
        bool? selectable,
        bool? enabled)
    {
        Id = id;
        Kind = kind;
        Model = model;
        TextModel = textModel;
        TooltipModel = tooltipModel;
        Action = action;
        SelectAction = selectAction;
        Toolbar = toolbar;
        Visible = visible;
        Selectable = selectable;
        Enabled = enabled;
    }

    internal int Id { get; }
    internal string Kind { get; }
    internal int? Model { get; }
    internal int? TextModel { get; }
    internal int? TooltipModel { get; }
    internal int? Action { get; }
    internal int? SelectAction { get; }
    internal bool Toolbar { get; }
    internal bool? Visible { get; }
    internal bool? Selectable { get; }
    internal bool? Enabled { get; }

    internal int? ResolvePressWireActionId() =>
        MusicRhmiSpine.Actions.TryGet(Id, out var row) && row.PressWireActionId is int press
            ? press
            : MusicRhmiSpine.WireActionFromDescription(Action, SelectAction, Kind);

    internal int? ResolveSelectWireActionId() =>
        MusicRhmiSpine.WireSelectActionFromDescription(Id, SelectAction);

    internal int? ResolveWireActionId() => ResolvePressWireActionId();
}

/// <summary>Layouts and model values for every RHMI handle, including apps that are not Music.</summary>
public sealed class RhmiLayoutBook
{
    private readonly Dictionary<int, Slot> _slots = [];
    private readonly Dictionary<int, List<RhmiParsedApp>> _rejected = [];

    public int Revision { get; private set; }

    /// <summary>
    /// DESCRIPTION of a refused upload. Kept for the model preview only; never rendered as HU menus.
    /// </summary>
    public void RememberRejected(int handle, IReadOnlyList<RhmiParsedApp> apps)
    {
        if (apps.Count == 0)
        {
            return;
        }

        _rejected[handle] = [.. apps];
        Revision++;
    }

    public IReadOnlyList<RhmiPreviewApp> Preview(Func<int, string?> appIdFor)
    {
        var preview = new List<RhmiPreviewApp>();
        foreach (var (handle, slot) in _slots)
        {
            if (_rejected.ContainsKey(handle))
            {
                continue;
            }

            preview.AddRange(slot.Apps.Select(app => PreviewApp(appIdFor(handle), app, slot, RhmiPreviewStore.Accepted)));
        }

        foreach (var (handle, apps) in _rejected)
        {
            var slot = _slots.GetValueOrDefault(handle) ?? new Slot();
            preview.AddRange(apps.Select(app => PreviewApp(appIdFor(handle), app, slot, RhmiPreviewStore.Rejected)));
        }

        return preview;
    }

    // The DESCRIPTION's own id first: the handle registry may hold a bootstrap guess.
    private static RhmiPreviewApp PreviewApp(string? registryId, RhmiParsedApp app, Slot slot, string status) =>
        new(
            string.IsNullOrWhiteSpace(app.Name) ? registryId : app.Name,
            app.ApplicationType,
            status,
            app.States.Select(state => new RhmiPreviewState(
                state.Id,
                state.Kind,
                state.TextModel,
                TextFor(slot, state.TextModel),
                StateShown(slot, state),
                state.Components.Select(component => new RhmiPreviewComponent(
                    component.Id,
                    component.Kind,
                    component.Toolbar,
                    component.Model,
                    component.TextModel ?? component.TooltipModel,
                    TextFor(slot, component.Model) ?? TextFor(slot, component.TextModel)
                        ?? TextFor(slot, component.TooltipModel),
                    component.Kind == "list" ? RowsFor(slot, component.Model) : [],
                    Shown(slot, component),
                    Selectable(slot, component),
                    Enabled(slot, component))).ToArray())).ToArray());

    public void Remember(int handle, IReadOnlyList<RhmiParsedApp> apps)
    {
        if (apps.Count == 0)
        {
            return;
        }

        var slot = SlotFor(handle);
        slot.Apps.Clear();
        slot.Apps.AddRange(apps);
        _rejected.Remove(handle);
        Revision++;
    }

    public bool KnowsModel(int handle, int modelId)
    {
        if (!_slots.TryGetValue(handle, out var slot))
        {
            return false;
        }

        foreach (var app in slot.Apps)
        {
            foreach (var state in app.States)
            {
                if (state.TextModel == modelId)
                {
                    return true;
                }

                foreach (var component in state.Components)
                {
                    if (component.Model == modelId
                        || component.TextModel == modelId
                        || component.TooltipModel == modelId)
                    {
                        return true;
                    }
                }
            }
        }

        return slot.Texts.ContainsKey(modelId) || slot.Lists.ContainsKey(modelId);
    }

    public void NoteModel(int handle, int modelId, string? text, IReadOnlyList<string>? rows)
    {
        var usefulRows = rows?
            .Where(IsMenuText)
            .Select(row => row.Trim())
            .ToArray() ?? [];
        var usefulText = IsMenuText(text) ? text!.Trim() : null;
        if (usefulRows.Length == 0 && usefulText is null)
        {
            return;
        }

        var slot = SlotFor(handle);
        if (usefulRows.Length > 0)
        {
            slot.Lists[modelId] = usefulRows;
        }

        if (usefulText is not null)
        {
            slot.Texts[modelId] = usefulText;
        }

        Revision++;
    }

    public void NoteProperty(int handle, int targetId, int propertyId, bool value)
    {
        var slot = SlotFor(handle);
        var map = propertyId switch
        {
            RhmiDescription.PropertyEnabled => slot.Enabled,
            RhmiDescription.PropertySelectable => slot.Selectable,
            RhmiDescription.PropertyVisible => slot.Visible,
            _ => null
        };
        if (map is null)
        {
            return;
        }

        if (map.TryGetValue(targetId, out var current) && current == value)
        {
            return;
        }

        map[targetId] = value;
        Revision++;
    }

    public void NoteListColumnWidth(int handle, int componentId, string spec)
    {
        if (string.IsNullOrWhiteSpace(spec))
        {
            return;
        }

        var slot = SlotFor(handle);
        if (slot.ListColumnWidths.TryGetValue(componentId, out var current)
            && string.Equals(current, spec, StringComparison.Ordinal))
        {
            return;
        }

        slot.ListColumnWidths[componentId] = spec.Trim();
        Revision++;
    }

    public int GetAudioHmiState(int handle) =>
        _slots.TryGetValue(handle, out var slot) ? slot.AudioHmiState : BasicId5ShellModels.StateNowPlaying;

    public void SetAudioHmiState(int handle, int stateId)
    {
        var slot = SlotFor(handle);
        if (slot.AudioHmiState == stateId)
        {
            return;
        }

        slot.AudioHmiState = stateId;
        Revision++;
    }

    public void EnsureDefaultAudioState(int handle, int stateId = BasicId5ShellModels.StateNowPlaying)
    {
        var slot = SlotFor(handle);
        if (slot.AudioHmiState == 0)
        {
            slot.AudioHmiState = stateId;
            Revision++;
        }
    }

    public IReadOnlyList<RhmiMenu> Render(Func<int, string?> appIdFor)
    {
        var menus = new List<RhmiMenu>();
        foreach (var (handle, slot) in _slots)
        {
            if (slot.Apps.Count == 0)
            {
                continue;
            }

            var registryId = appIdFor(handle);
            if (string.Equals(registryId, MusicRhmiSpine.MusicAppId, StringComparison.Ordinal))
            {
                continue;
            }

            for (var index = 0; index < slot.Apps.Count; index++)
            {
                var menu = Build(handle, index, slot, registryId);
                if (menu.Rows.Count > 0)
                {
                    menus.Add(menu);
                }
            }
        }

        return menus;
    }

    /// <summary>
    /// Toolbar labels AAIdrive writes onto the shared music layout.
    /// The row id ends with the button's role (apps, browse, now, actions, prev, next, …).
    /// </summary>
    public IReadOnlyList<RhmiMenu> RenderToolbar(Func<int, string?> appIdFor)
    {
        var menus = new List<RhmiMenu>();
        foreach (var (handle, slot) in _slots)
        {
            if (!string.Equals(appIdFor(handle), MusicRhmiSpine.MusicAppId, StringComparison.Ordinal)
                && slot.Apps.All(app => app.ApplicationType != "Multimedia"))
            {
                continue;
            }

            foreach (var app in slot.Apps.Where(app => app.ApplicationType is null or "Multimedia"))
            {
                var audio = app.States.FirstOrDefault(state => state.Kind == "audioHmiState");
                var toolbar = app.States.FirstOrDefault(state => state.Kind == "toolbarHmiState");
                var state = audio ?? toolbar;
                if (state is null)
                {
                    continue;
                }

                var roles = state.Kind == "audioHmiState" ? AudioRoles : ToolbarRoles;
                var rows = new List<RhmiMenuRow>();
                var buttons = state.Components.Where(component => component.Toolbar).ToList();
                for (var i = 0; i < buttons.Count; i++)
                {
                    var button = buttons[i];
                    if (!Shown(slot, button))
                    {
                        continue;
                    }

                    var text = TextFor(slot, button.TooltipModel);
                    if (text is null)
                    {
                        continue;
                    }

                    var role = i < roles.Length ? roles[i] : "item" + i;
                    var press = button.ResolvePressWireActionId()
                        ?? MusicRhmiSpine.WireActionFromToolbarRole(role);
                    rows.Add(new RhmiMenuRow(
                        button.Id + "." + role,
                        text,
                        role == "now" || Selectable(slot, button),
                        role == "now" || Enabled(slot, button),
                        press,
                        button.ResolveSelectWireActionId()));
                }

                if (rows.Count > 0)
                {
                    menus.Add(new RhmiMenu(handle + ":toolbar:" + state.Id, "Menü", MusicRhmiSpine.MusicAppId, rows));
                }
            }
        }

        return menus;
    }

    /// <summary>Apps, browse and actions pages of the shared music layout, one menu per role.</summary>
    public IReadOnlyList<RhmiMenu> RenderMusicPages(Func<int, string?> appIdFor)
    {
        var menus = new List<RhmiMenu>();
        foreach (var (handle, slot) in _slots)
        {
            if (!string.Equals(appIdFor(handle), MusicRhmiSpine.MusicAppId, StringComparison.Ordinal))
            {
                continue;
            }

            var app = slot.Apps.FirstOrDefault(candidate => candidate.ApplicationType is null or "Multimedia");
            if (app is null)
            {
                continue;
            }

            AddPage(menus, handle, slot, app, "apps", [11]);
            AddPage(menus, handle, slot, app, "browse", [16, 20, 21, 22]);
            AddPage(menus, handle, slot, app, "actions", [18]);
        }

        return menus;
    }

    public void EnsureMusicLayout(int handle)
    {
        if (_slots.TryGetValue(handle, out var slot) && slot.Apps.Count > 0)
        {
            return;
        }

        var apps = MusicLayoutSeed.Load();
        if (apps.Count > 0)
        {
            Remember(handle, apps);
        }
    }

    private void AddPage(
        List<RhmiMenu> menus,
        int handle,
        Slot slot,
        RhmiParsedApp app,
        string role,
        int[] stateIds)
    {
        RhmiMenu? best = null;
        foreach (var stateId in stateIds)
        {
            var state = app.States.FirstOrDefault(candidate => candidate.Id == stateId);
            if (state is null)
            {
                continue;
            }

            var menu = BuildState(handle, role, slot, state);
            if (menu.Rows.Count == 0)
            {
                continue;
            }

            if (best is null || menu.Rows.Count > best.Rows.Count)
            {
                best = menu;
            }
        }

        if (best is not null)
        {
            menus.Add(best);
        }
    }

    private static RhmiMenu BuildState(int handle, string role, Slot slot, RhmiParsedState state)
    {
        var title = TextFor(slot, state.TextModel) ?? role switch
        {
            "apps" => "Apps",
            "browse" => "Durchsuchen",
            "actions" => "Aktionen",
            _ => "Menü"
        };
        var rows = new List<RhmiMenuRow>();
        foreach (var component in state.Components)
        {
            if (component.Toolbar)
            {
                continue;
            }

            // The template marks page lists hidden until the car focuses that state.
            // A live rhmi_setProperty still hides a row. Filled models are the page.
            if (slot.Visible.TryGetValue(component.Id, out var liveVisible) && !liveVisible)
            {
                continue;
            }

            if (component.Kind == "list")
            {
                var list = RowsFor(slot, component.Model);
                for (var row = 0; row < list.Count; row++)
                {
                    rows.Add(new RhmiMenuRow(
                        component.Id + "." + row,
                        list[row],
                        Selectable(slot, component),
                        Enabled(slot, component),
                        component.ResolvePressWireActionId(),
                        component.ResolveSelectWireActionId()));
                }
            }
        }

        return new RhmiMenu(handle + ":page:" + role, title, MusicRhmiSpine.MusicAppId, rows);
    }

    private static readonly string[] AudioRoles = ["apps", "browse", "now", "actions", "shuffle", "repeat"];
    private static readonly string[] ToolbarRoles = ["apps", "browse", "now", "extra", "actions", "shuffle", "prev", "next"];

    private static RhmiMenu Build(int handle, int index, Slot slot, string? registryId)
    {
        var app = slot.Apps[index];
        var appId = string.IsNullOrWhiteSpace(registryId) ? app.Name ?? app.ApplicationType : registryId;
        var state = ChooseState(slot, app);
        var title = TextFor(slot, state.TextModel) ?? FallbackTitle(appId);
        var rows = new List<RhmiMenuRow>();
        foreach (var component in state.Components)
        {
            if (component.Toolbar || !Shown(slot, component))
            {
                continue;
            }

            if (component.Kind == "list")
            {
                var list = RowsFor(slot, component.Model);
                for (var row = 0; row < list.Count; row++)
                {
                    rows.Add(new RhmiMenuRow(
                        component.Id + "." + row,
                        list[row],
                        Selectable(slot, component),
                        Enabled(slot, component),
                        component.ResolvePressWireActionId(),
                        component.ResolveSelectWireActionId()));
                }

                continue;
            }

            if (component.Kind == "label" && component.Model == state.TextModel)
            {
                continue;
            }

            var text = TextFor(slot, component.Model) ?? TextFor(slot, component.TextModel);
            if (text is null || text.Equals(title, StringComparison.Ordinal))
            {
                continue;
            }

            var selectable = component.Kind != "label" && Selectable(slot, component);
            rows.Add(new RhmiMenuRow(
                component.Id + ".0",
                text,
                selectable,
                Enabled(slot, component),
                component.ResolvePressWireActionId(),
                component.ResolveSelectWireActionId()));
        }

        return new RhmiMenu(handle + ":" + index + ":" + state.Id, title, appId, rows);
    }

    private static RhmiParsedState ChooseState(Slot slot, RhmiParsedApp app)
    {
        var states = app.States;
        var forced = states.Where(state => slot.Visible.TryGetValue(state.Id, out var visible) && visible).ToList();
        var shown = states.Where(state => StateShown(slot, state)).ToList();
        var pool = forced.Count > 0 ? forced : shown.Count > 0 ? shown : states.ToList();
        return pool
            .Select(state => (state, rows: CountListRows(slot, state), texts: CountTexts(slot, state)))
            .OrderByDescending(scored => scored.rows)
            .ThenByDescending(scored => scored.texts)
            .First()
            .state;
    }

    private static int CountListRows(Slot slot, RhmiParsedState state) =>
        state.Components.Where(component => component.Kind == "list" && Shown(slot, component))
            .Sum(component => RowsFor(slot, component.Model).Count);

    private static int CountTexts(Slot slot, RhmiParsedState state) =>
        state.Components.Count(component =>
            component.Kind != "list"
            && Shown(slot, component)
            && (TextFor(slot, component.Model) ?? TextFor(slot, component.TextModel)) is not null);

    private static bool StateShown(Slot slot, RhmiParsedState state) =>
        slot.Visible.TryGetValue(state.Id, out var live) ? live : state.Visible ?? true;

    private static bool Shown(Slot slot, RhmiParsedComponent component) =>
        slot.Visible.TryGetValue(component.Id, out var live) ? live : component.Visible ?? true;

    private static bool Selectable(Slot slot, RhmiParsedComponent component) =>
        slot.Selectable.TryGetValue(component.Id, out var live) ? live : component.Selectable ?? true;

    private static bool Enabled(Slot slot, RhmiParsedComponent component) =>
        slot.Enabled.TryGetValue(component.Id, out var live) ? live : component.Enabled ?? true;

    private static IReadOnlyList<string> RowsFor(Slot slot, int? modelId)
    {
        if (modelId is null)
        {
            return [];
        }

        if (slot.Lists.TryGetValue(modelId.Value, out var rows) && rows.Length > 0)
        {
            return rows;
        }

        return slot.Texts.TryGetValue(modelId.Value, out var one) ? [one] : [];
    }

    private static string? TextFor(Slot slot, int? modelId)
    {
        if (modelId is null)
        {
            return null;
        }

        return slot.Texts.TryGetValue(modelId.Value, out var text) ? text : null;
    }

    private static string FallbackTitle(string? appId)
    {
        if (string.IsNullOrWhiteSpace(appId))
        {
            return "Menü";
        }

        var parts = appId.Split('.', '-', '/');
        for (var i = parts.Length - 1; i >= 0; i--)
        {
            if (parts[i].Length < 3)
            {
                continue;
            }

            if (parts[i].Equals("application", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            return parts[i];
        }

        return "Menü";
    }

    private static bool IsMenuText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > 240)
        {
            return false;
        }

        foreach (var ch in text)
        {
            if (char.IsControl(ch))
            {
                return false;
            }
        }

        return true;
    }

    private Slot SlotFor(int handle)
    {
        if (!_slots.TryGetValue(handle, out var slot))
        {
            slot = new Slot();
            _slots[handle] = slot;
        }

        return slot;
    }

    private sealed class Slot
    {
        public List<RhmiParsedApp> Apps { get; } = [];
        public Dictionary<int, string> Texts { get; } = [];
        public Dictionary<int, string[]> Lists { get; } = [];
        public Dictionary<int, bool> Visible { get; } = [];
        public Dictionary<int, bool> Selectable { get; } = [];
        public Dictionary<int, bool> Enabled { get; } = [];
        public Dictionary<int, string> ListColumnWidths { get; } = [];
        public int AudioHmiState { get; set; }
    }
}
