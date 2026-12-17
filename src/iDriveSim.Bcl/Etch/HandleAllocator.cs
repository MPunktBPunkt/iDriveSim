namespace iDriveSim.Bcl.Etch;

/// <summary>First handles from 075256, not HU constants. The message ID seed is synthetic.</summary>
public sealed record FieldSequenceStarts(int Am = 1, int Rhmi = 21, int Cds = 6, long MessageId = (1L << 50) + 1)
{
    public static FieldSequenceStarts ObservedProfile { get; } = new();
}

internal sealed class HandleAllocator(bool field, FieldSequenceStarts starts)
{
    private int _shared = 10;
    private int _am = starts.Am;
    private int _rhmi = starts.Rhmi;
    private int _cds = starts.Cds;
    private readonly HashSet<(ushort, string)> _connected = [];

    public bool TryAllocate(string service, ushort source, string? appId, out int handle)
    {
        if (field && service == "rhmi" && !string.IsNullOrEmpty(appId) && !_connected.Add((source, appId)))
        {
            handle = 0;
            return false;
        }
        handle = field ? checked(service switch
        {
            "am" => _am++,
            "rhmi" => _rhmi++,
            "cds" => _cds++,
            _ => _shared++
        }) : _shared++;
        return true;
    }

    public void Close(ushort source) => _connected.RemoveWhere(app => app.Item1 == source);
}
