using FluentAssertions;
using iDriveSim.Transport.BlueZ;

namespace iDriveSim.Transport.Tests;

public class NativeBluetoothProbeTests
{
    [Fact]
    public void Probe_does_not_throw()
    {
        var ok = NativeBluetoothProbe.IsAfBluetoothAvailable(out var detail);
        detail.Should().NotBeNullOrWhiteSpace();
        // In this LXC we expect false; do not hard-fail if environment differs.
        _ = ok;
    }
}
