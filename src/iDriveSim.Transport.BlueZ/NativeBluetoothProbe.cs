using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace iDriveSim.Transport.BlueZ;

public static class NativeBluetoothProbe
{
    // Linux AF_BLUETOOTH = 31
    private const AddressFamily AfBluetooth = (AddressFamily)31;
    private const ProtocolType BtProtoRfcomm = (ProtocolType)3;

    public static bool IsAfBluetoothAvailable(out string detail)
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
        {
            detail = "not Linux";
            return false;
        }

        try
        {
            using var socket = new Socket(AfBluetooth, SocketType.Stream, BtProtoRfcomm);
            detail = "AF_BLUETOOTH socket created";
            return true;
        }
        catch (SocketException ex)
        {
            detail = $"AF_BLUETOOTH unavailable: {ex.SocketErrorCode} ({ex.Message})";
            return false;
        }
        catch (Exception ex)
        {
            detail = $"AF_BLUETOOTH probe failed: {ex.GetType().Name}: {ex.Message}";
            return false;
        }
    }
}
