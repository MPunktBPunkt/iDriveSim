using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using iDriveSim.Core.Logging;

namespace iDriveSim.Hosting.Tracing;

/// <summary>
/// Multi-file session event log: one JSONL per category under a run directory.
/// Line shape: <c>{"ts":"…Z","event":"…",…fields}</c> (UTC, round-trip ISO-8601).
/// </summary>
public sealed class SessionEventLog : ITraceSink, IDisposable
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = false,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly object _gate = new();
    private readonly ConcurrentDictionary<string, StreamWriter> _writers = new(StringComparer.Ordinal);
    private bool _disposed;

    public SessionEventLog(string rootDirectory, string? runId = null)
    {
        RunId = string.IsNullOrWhiteSpace(runId)
            ? DateTimeOffset.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture)
            : runId.Trim();
        Directory = Path.GetFullPath(Path.Combine(rootDirectory, RunId));
        System.IO.Directory.CreateDirectory(Directory);
    }

    public string RunId { get; }
    public string Directory { get; }

    public void WriteMeta(object meta)
    {
        var path = Path.Combine(Directory, "meta.json");
        var payload = new Dictionary<string, object?>
        {
            ["ts"] = DateTimeOffset.UtcNow.ToString("O"),
            ["run_id"] = RunId,
            ["directory"] = Directory,
        };
        foreach (var prop in meta.GetType().GetProperties())
        {
            payload[ToSnake(prop.Name)] = prop.GetValue(meta);
        }

        System.IO.File.WriteAllText(path, JsonSerializer.Serialize(payload, JsonOpts) + "\n");
    }

    /// <summary>Structured event into <paramref name="category"/>.jsonl.</summary>
    public void Emit(string category, string eventName, IReadOnlyDictionary<string, object?>? fields = null)
    {
        var row = new Dictionary<string, object?>
        {
            ["ts"] = DateTimeOffset.UtcNow.ToString("O"),
            ["event"] = eventName,
        };
        if (fields is not null)
        {
            foreach (var (k, v) in fields)
            {
                row[k] = v;
            }
        }

        Append(NormalizeCategory(category), row);
    }

    public void Write(TraceEvent traceEvent)
    {
        var category = NormalizeCategory(traceEvent.Category);
        var row = new Dictionary<string, object?>
        {
            ["ts"] = traceEvent.Timestamp.ToString("O"),
            ["event"] = InferEventName(traceEvent),
            ["direction"] = traceEvent.Direction.ToString(),
            ["message"] = traceEvent.Message,
            ["session"] = traceEvent.SessionId,
            ["hex"] = traceEvent.HexPreview,
        };
        Append(category, row);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        foreach (var w in _writers.Values)
        {
            w.Flush();
            w.Dispose();
        }

        _writers.Clear();
    }

    private void Append(string category, Dictionary<string, object?> row)
    {
        var line = JsonSerializer.Serialize(row, JsonOpts);
        lock (_gate)
        {
            var writer = _writers.GetOrAdd(category, cat =>
            {
                var path = Path.Combine(Directory, cat + ".jsonl");
                return new StreamWriter(new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read))
                {
                    AutoFlush = true,
                };
            });
            writer.WriteLine(line);
        }
    }

    private static string NormalizeCategory(string category)
    {
        var c = string.IsNullOrWhiteSpace(category) ? "misc" : category.Trim().ToLowerInvariant();
        return c switch
        {
            "session" => "session",
            "transport" => "transport",
            "bcl" => "bcl",
            "etch" => "etch",
            "sas" => "sas",
            _ => "misc",
        };
    }

    private static string InferEventName(TraceEvent e)
    {
        var msg = e.Message ?? "";
        if (msg.StartsWith("etch_tx", StringComparison.Ordinal))
        {
            var idx = msg.IndexOf("event=", StringComparison.Ordinal);
            if (idx >= 0)
            {
                var rest = msg[(idx + 6)..];
                var end = rest.IndexOf(' ');
                return end < 0 ? rest : rest[..end];
            }
        }

        if (msg.StartsWith("frame ", StringComparison.Ordinal))
        {
            return "bcl_frame";
        }

        if (msg.StartsWith("rx ", StringComparison.Ordinal))
        {
            return "bcl_rx";
        }

        if (msg.StartsWith("tx ", StringComparison.Ordinal))
        {
            return "bcl_tx";
        }

        return e.Category.ToLowerInvariant();
    }

    private static string ToSnake(string name)
    {
        Span<char> buf = stackalloc char[name.Length * 2];
        var n = 0;
        for (var i = 0; i < name.Length; i++)
        {
            var ch = name[i];
            if (char.IsUpper(ch) && i > 0)
            {
                buf[n++] = '_';
            }

            buf[n++] = char.ToLowerInvariant(ch);
        }

        return new string(buf[..n]);
    }
}
