using System.Text.Json;
using System.Text.Json.Serialization;

namespace iDriveSim.MenuApp;

internal sealed record MenuItem(string Id, string Label, bool Enabled = true,
    string? TargetPageId = null, string? Action = null, string? Status = null);

internal sealed record MenuPage(string Id, string Title, MenuItem[] Items);

internal sealed record MenuDefinition(string AppId, string Label, string RootPageId, MenuPage[] Pages)
{
    public static MenuDefinition Load(Stream stream)
    {
        using var document = JsonDocument.Parse(stream);
        var menu = MenuJson.Read<MenuDefinition>(document.RootElement);
        menu.Validate();
        return menu;
    }

    private void Validate()
    {
        CheckId(AppId, "appId");
        CheckText(Label, "label");
        CheckId(RootPageId, "rootPageId");
        if (Pages is not { Length: > 0 })
            throw new InvalidDataException("pages muss mindestens eine Seite enthalten.");

        var pageIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var page in Pages)
        {
            if (page is null) throw new InvalidDataException("Leere Seite in pages.");
            CheckId(page.Id, "page.id");
            if (!pageIds.Add(page.Id)) throw new InvalidDataException($"Doppelte Seiten-ID: {page.Id}");
            CheckText(page.Title, $"title ({page.Id})");
            if (page.Items is null) throw new InvalidDataException($"items fehlt auf Seite {page.Id}.");
            if (page.Items.Length > 128) throw new InvalidDataException($"Seite {page.Id}: maximal 128 Einträge.");

            var itemIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in page.Items)
            {
                if (item is null) throw new InvalidDataException($"Leerer Eintrag auf Seite {page.Id}.");
                CheckId(item.Id, $"item.id ({page.Id})");
                var location = $"{page.Id}/{item.Id}";
                if (!itemIds.Add(item.Id)) throw new InvalidDataException($"Doppelte Eintrags-ID: {location}");
                CheckText(item.Label, $"label ({location})");
                if (item.TargetPageId is not null) CheckId(item.TargetPageId, $"targetPageId ({location})");
                if (item.Action is not null) CheckId(item.Action, $"action ({location})");
                if (item.Status is not null) CheckText(item.Status, $"status ({location})");
                if ((item.TargetPageId is not null && item.Action is not null) ||
                    (item.Enabled && item.TargetPageId is null && item.Action is null))
                    throw new InvalidDataException($"Eintrag {location}: genau ein Ziel oder eine Aktion erwartet.");
                if (item.Status is not null && item.Action is null)
                    throw new InvalidDataException($"Status ohne Aktion: {location}");
            }
        }

        if (!pageIds.Contains(RootPageId)) throw new InvalidDataException($"Unbekannte Startseite: {RootPageId}");
        foreach (var page in Pages)
            foreach (var item in page.Items)
                if (item.TargetPageId is { } target && !pageIds.Contains(target))
                    throw new InvalidDataException($"Unbekannte Zielseite {target} in {page.Id}/{item.Id}.");
    }

    private static void CheckText(string? value, string field)
    {
        if (string.IsNullOrWhiteSpace(value)) throw new InvalidDataException($"Fehlender Text: {field}");
        if (value.Length > 256 || value.Any(char.IsControl))
            throw new InvalidDataException($"Ungültiger Text: {field} (maximal 256 Zeichen, einzeilig).");
    }

    private static void CheckId(string? value, string field)
    {
        if (string.IsNullOrEmpty(value) || value.Length > 128 || !char.IsAsciiLetterOrDigit(value[0]) ||
            value.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('.' or '_' or '-')))
            throw new InvalidDataException($"Ungültige ID: {field} (erwartet: [A-Za-z0-9][A-Za-z0-9._-]*).");
    }
}

internal static class MenuJson
{
    internal static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    internal static T Read<T>(JsonElement element) where T : class
    {
        RejectDuplicateKeys(element);
        return element.Deserialize<T>(Options) ?? throw new JsonException("JSON-Objekt erwartet.");
    }

    private static void RejectDuplicateKeys(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray()) RejectDuplicateKeys(item);
        }
        else if (element.ValueKind == JsonValueKind.Object)
        {
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in element.EnumerateObject())
            {
                if (!keys.Add(property.Name)) throw new JsonException($"Doppelter JSON-Schlüssel: {property.Name}");
                RejectDuplicateKeys(property.Value);
            }
        }
    }
}
