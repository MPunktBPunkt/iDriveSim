using System.Threading.Channels;
using iDriveSim.Bcl.Etch;
using iDriveSim.Core.Runtime;

namespace iDriveSim.Hosting;

/// <summary>
/// HU-initiated events for the most recent raw Etch tunnel connection.
/// Bodies are built under the stub's locks and only written by that connection's loop.
/// </summary>
public sealed class TunnelPhoneControl : IPhoneAvControl
{
    private readonly object _gate = new();
    private Link? _current;

    public sealed class Link : IDisposable
    {
        private readonly TunnelPhoneControl _owner;
        private readonly Channel<byte[]> _outbox = Channel.CreateUnbounded<byte[]>(
            new UnboundedChannelOptions { SingleReader = true });

        internal Link(TunnelPhoneControl owner, EtchSasStub stub, ushort source, CdsLabHub? hub)
        {
            _owner = owner;
            Stub = stub;
            Source = source;
            hub?.Register(stub);
            _hub = hub;
        }

        private readonly CdsLabHub? _hub;

        internal EtchSasStub Stub { get; }
        internal ushort Source { get; }
        public ChannelReader<byte[]> Outbox => _outbox.Reader;
        internal bool Post(byte[] body) => _outbox.Writer.TryWrite(body);

        public void Dispose()
        {
            _hub?.Unregister(Stub);
            _outbox.Writer.TryComplete();
            _owner.Release(this);
        }
    }

    private readonly CdsLabHub? _cdsHub;

    public TunnelPhoneControl(CdsLabHub? cdsHub = null) => _cdsHub = cdsHub;

    public Link Attach(EtchSasStub stub, ushort source)
    {
        var link = new Link(this, stub, source, _cdsHub);
        lock (_gate) _current = link;
        return link;
    }

    public bool IsAttached
    {
        get { lock (_gate) return _current != null; }
    }

    private void Release(Link link)
    {
        lock (_gate)
        {
            if (ReferenceEquals(_current, link)) _current = null;
        }
    }

    private delegate bool Builder(EtchSasStub stub, out ushort source, out byte[] body);

    private bool Send(Builder build)
    {
        Link? link;
        lock (_gate) link = _current;
        // A tunnel connection carries a single source; never redirect to another client.
        return link != null && build(link.Stub, out var source, out var body)
            && source == link.Source && link.Post(body);
    }

    public bool SkipTrack(bool next) =>
        Send((EtchSasStub stub, out ushort src, out byte[] body) => stub.TryCreateMultimediaButton(next, out src, out body));

    public bool StartApp(string previewId) =>
        Send((EtchSasStub stub, out ushort src, out byte[] body) => stub.TryCreateAppStart(previewId, out src, out body));

    public bool SendRhmiAction(int handle, int actionId, int? componentId = null) =>
        Send((EtchSasStub stub, out ushort src, out byte[] body) =>
            stub.TryCreateRhmiOnActionEvent(handle, actionId, componentId, out src, out body));
}
