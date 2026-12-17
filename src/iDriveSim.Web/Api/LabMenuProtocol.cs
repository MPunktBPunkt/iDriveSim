using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using iDriveSim.Core.Runtime;

namespace iDriveSim.Web.Api;

internal sealed class LabMenuProtocolException(WebSocketCloseStatus status, string reason) : Exception(reason)
{
    public WebSocketCloseStatus Status { get; } = status;
}

internal static class LabMenuProtocol
{
    internal const int MaxMessageBytes = 64 * 1024;
    private const int MaxId = 128;
    private const int MaxText = 256;
    private const int MaxItems = 128;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public static (string AppId, string Label) ReadRegistration(ReadOnlyMemory<byte> bytes) =>
        Parse(bytes, root =>
        {
            CheckFields(root, "type", "appId", "label");
            if (Text(root, "type") != "register") throw Invalid("Expected register");
            return (Id(root, "appId"), Text(root, "label"));
        });

    public static (long RequestId, LabMenuPage? Page) ReadReply(ReadOnlyMemory<byte> bytes) =>
        Parse<(long, LabMenuPage?)>(bytes, root =>
        {
            if (!root.TryGetProperty("requestId", out var request) || request.ValueKind != JsonValueKind.Number ||
                !request.TryGetInt64(out long requestId) || requestId <= 0)
                throw Invalid("Expected positive requestId");

            switch (Text(root, "type"))
            {
                case "exit":
                    CheckFields(root, "type", "requestId");
                    return (requestId, null);
                case "screen":
                    CheckFields(root, "type", "requestId", "pageId", "title", "items", "focusId", "status");
                    return (requestId, ReadPage(root));
                default:
                    throw Invalid("Expected screen or exit");
            }
        });

    private static LabMenuPage ReadPage(JsonElement root)
    {
        if (!root.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array ||
            items.GetArrayLength() > MaxItems)
            throw Invalid("Expected at most 128 items");

        var entries = new List<LabMenuItem>(items.GetArrayLength());
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in items.EnumerateArray())
        {
            CheckFields(item, "id", "label", "enabled");
            var id = Id(item, "id");
            if (!ids.Add(id)) throw Invalid("Duplicate item id");
            if (!item.TryGetProperty("enabled", out var enabled) ||
                enabled.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                throw Invalid("Expected boolean enabled");
            entries.Add(new LabMenuItem(id, Text(item, "label"), enabled.GetBoolean()));
        }

        string? focus = Present(root, "focusId") ? Id(root, "focusId") : null;
        if (focus is not null && !ids.Contains(focus)) throw Invalid("Unknown focusId");
        var status = Present(root, "status") ? Text(root, "status", allowEmpty: true) : null;
        return new LabMenuPage(Id(root, "pageId"), Text(root, "title"), entries, focus, status);
    }

    private static T Parse<T>(ReadOnlyMemory<byte> bytes, Func<JsonElement, T> read)
    {
        try
        {
            StrictUtf8.GetCharCount(bytes.Span);
            using var json = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 8 });
            if (json.RootElement.ValueKind != JsonValueKind.Object) throw Invalid("Expected JSON object");
            return read(json.RootElement);
        }
        catch (Exception ex) when (ex is DecoderFallbackException or JsonException or InvalidOperationException)
        {
            // JsonElement.GetString also rejects unpaired surrogates in JSON escapes.
            throw new LabMenuProtocolException(WebSocketCloseStatus.InvalidPayloadData, "Invalid UTF-8 JSON");
        }
    }

    private static void CheckFields(JsonElement obj, params string[] allowed)
    {
        if (obj.ValueKind != JsonValueKind.Object) throw Invalid("Expected object");
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var field in obj.EnumerateObject())
        {
            if (!allowed.Contains(field.Name, StringComparer.Ordinal) || !seen.Add(field.Name))
                throw Invalid("Unknown or duplicate property");
        }
    }

    private static bool Present(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null;

    private static string Text(JsonElement obj, string name, int max = MaxText, bool allowEmpty = false)
    {
        if (!obj.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String ||
            value.GetString() is not { } s || s.Length > max || s.Any(char.IsControl) ||
            (!allowEmpty && string.IsNullOrWhiteSpace(s)))
            throw Invalid($"Invalid {name}");
        return s;
    }

    private static string Id(JsonElement obj, string name)
    {
        var id = Text(obj, name, MaxId);
        if (id.Any(char.IsWhiteSpace)) throw Invalid($"Invalid {name}");
        return id;
    }

    private static LabMenuProtocolException Invalid(string reason) =>
        new(WebSocketCloseStatus.PolicyViolation, reason);
}
