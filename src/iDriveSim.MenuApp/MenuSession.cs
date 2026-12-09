using System.Text.Json.Serialization;

namespace iDriveSim.MenuApp;

internal sealed record MenuInput(string Type, long RequestId, string Action,
    [property: JsonRequired] string? PageId, [property: JsonRequired] string? ItemId);
internal sealed record ScreenItem(string Id, string Label, bool Enabled);
internal sealed record Screen(long RequestId, string PageId, string Title, ScreenItem[] Items,
    string? FocusId, string? Status)
{
    public string Type => "screen";
}

internal sealed class MenuSession
{
    private sealed record Frame(MenuPage Page, string? FocusId);

    private readonly MenuDefinition _menu;
    private readonly TextWriter _log;
    private readonly Dictionary<string, MenuPage> _pages;
    private readonly Stack<Frame> _parents = new();
    private Frame _current;

    public MenuSession(MenuDefinition menu, TextWriter log)
    {
        _menu = menu;
        _log = log;
        _pages = menu.Pages.ToDictionary(p => p.Id, StringComparer.Ordinal);
        _current = Enter(_pages[menu.RootPageId]);
    }

    public object Handle(MenuInput input)
    {
        if (input.Type != "input" || input.RequestId <= 0 ||
            input.Action is not ("open" or "back" or "activate"))
            throw new InvalidDataException("Ungültige input-Nachricht: type, requestId oder action.");

        if (input.Action == "open")
        {
            _parents.Clear();
            _current = Enter(_pages[_menu.RootPageId]);
        }
        else if (input.PageId is null || input.PageId == _current.Page.Id)
        {
            if (input.Action == "back")
            {
                if (!_parents.TryPop(out var parent)) return new { type = "exit", input.RequestId };
                _current = parent;
            }
            else if (_current.Page.Items.FirstOrDefault(i => i.Id == input.ItemId) is { Enabled: true } item)
            {
                _current = _current with { FocusId = item.Id };
                _log.WriteLine($"activate pageId={_current.Page.Id} itemId={item.Id}" +
                    (item.Action is null ? "" : $" action={item.Action}"));
                if (item.TargetPageId is { } target)
                {
                    _parents.Push(_current);
                    _current = Enter(_pages[target]);
                }
                else return Show(input.RequestId, item.Status ?? item.Label);
            }
        }

        return Show(input.RequestId);
    }

    private static Frame Enter(MenuPage page) => new(page, page.Items.FirstOrDefault(i => i.Enabled)?.Id);

    private Screen Show(long requestId, string? status = null) =>
        MakeScreen(requestId, _current.Page, _current.FocusId, status);

    internal static Screen MakeScreen(long requestId, MenuPage page, string? focusId, string? status) =>
        new(requestId, page.Id, page.Title,
            page.Items.Select(i => new ScreenItem(i.Id, i.Label, i.Enabled)).ToArray(), focusId, status);
}
