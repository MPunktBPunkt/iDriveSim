using System.Text;

namespace iDriveSim.Bcl.Etch;

/// <summary>
/// Apache Etch BinaryTaggedData type/field hash (org.apache.etch.util.Hash, seed 5381).
/// MEASURED: resolves 100% of F20 Etch headers (DEEP_FORENSIC_ETCH_SAS_20261116).
/// </summary>
public static class EtchSdbm
{
    public static uint Hash(string name)
    {
        uint h = 5381;
        foreach (var b in Encoding.UTF8.GetBytes(name))
        {
            h = (b + (h << 6) + (h << 16) - h) & 0xFFFFFFFFu;
        }

        return h;
    }

    public static uint BmwRemoting(string shortName) =>
        Hash($"de.bmw.idrive.BMWRemoting.{shortName}");
}
