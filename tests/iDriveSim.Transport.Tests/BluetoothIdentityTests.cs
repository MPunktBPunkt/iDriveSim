using System.Diagnostics;
using FluentAssertions;
using iDriveSim.Transport.BlueZ;

namespace iDriveSim.Transport.Tests;

public class BluetoothIdentityTests
{
    [Fact]
    public void Address_is_a_bluetooth_address()
    {
        BluetoothIdentity.IsAddress("00:1A:7D:DA:71:02").Should().BeTrue();
        BluetoothIdentity.IsAddress("hci1").Should().BeFalse();
        BluetoothIdentity.IsAddress("/dev/bus/usb/002/046").Should().BeFalse();
    }

    [Fact]
    public void Bridge_unit_pins_class_by_address()
    {
        var unit = BlueZHostBridgeController.ServiceUnitText(new BlueZHostOptions
        {
            AdapterAddress = "00:1a:7d:da:71:02"
        });

        unit.Should().Contain("bt_host_identity.py pin --adapter 00:1A:7D:DA:71:02");
        unit.Should().Contain("--class 0x340408");
        unit.Should().Contain("--name \"BMW 38304\"");
        unit.Should().NotContain("hci");
        unit.Should().NotContain("/dev/bus/usb");
    }

    [Fact]
    public void Bridge_unit_rejects_a_port_or_index()
    {
        var act = () => BlueZHostBridgeController.ServiceUnitText(new BlueZHostOptions
        {
            AdapterAddress = "hci1"
        });
        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Identity_script_self_test()
    {
        var script = BluetoothIdentity.FindScript();
        var start = new ProcessStartInfo("python3")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        start.ArgumentList.Add(script);
        start.ArgumentList.Add("self-test");
        using var proc = Process.Start(start) ?? throw new InvalidOperationException("python3");
        var stdout = proc.StandardOutput.ReadToEnd();
        var stderr = proc.StandardError.ReadToEnd();
        proc.WaitForExit();
        proc.ExitCode.Should().Be(0, stdout + stderr);
        stdout.Should().Contain("self-test ok");
    }
}
