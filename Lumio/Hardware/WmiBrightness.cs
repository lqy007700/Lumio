#nullable enable

using System;
using System.Linq;
using System.Management;

namespace Lumio.Hardware;

internal static class WmiBrightness
{
    private const string Scope = @"root\wmi";
    private const string Setter = "WmiSetBrightness";

    internal static BrightnessDevice? Open(DisplayTarget target)
    {
        // The interface path contains the full PnP instance, including the connector-specific UID.
        // WMI normally appends an instance index such as "_0" to that same ID.
        string[] parts = target.Id.Split('#');
        if (parts.Length != 4 || !parts[0].Equals(@"\\?\DISPLAY", StringComparison.OrdinalIgnoreCase) ||
            parts[1].Length == 0 || parts[2].Length == 0)
            return null;
        string pnpId = $@"DISPLAY\{parts[1]}\{parts[2]}";

        string? instance = null;
        byte current = 0;
        byte[] levels = Array.Empty<byte>();
        using (var query = new ManagementObjectSearcher(Scope, "SELECT * FROM WmiMonitorBrightness"))
        using (var rows = query.Get())
        {
            foreach (ManagementObject row in rows)
            {
                using (row)
                {
                    if (row["Active"] is not true || row["InstanceName"] is not string name || !Matches(name, pnpId))
                        continue;
                    if (instance != null || row["CurrentBrightness"] is not byte value || value > 100 ||
                        row["Level"] is not byte[] supported)
                        return null;

                    instance = name;
                    current = value;
                    levels = supported.Where(level => level <= 100).Distinct().OrderBy(level => level).ToArray();
                }
            }
        }
        if (instance == null || levels.Length < 2)
            return null;

        string? path = null;
        using (var query = new ManagementObjectSearcher(Scope, "SELECT * FROM WmiMonitorBrightnessMethods"))
        using (var rows = query.Get())
        {
            foreach (ManagementObject row in rows)
            {
                using (row)
                {
                    if (row["Active"] is not true || !instance.Equals(row["InstanceName"] as string, StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (path != null)
                        return null;
                    using var parameters = row.GetMethodParameters(Setter);
                    if (parameters == null)
                        return null;
                    path = row.Path.Path;
                }
            }
        }
        if (string.IsNullOrEmpty(path) || !target.IsCurrent())
            return null;

        // Keep the provider's escaped object path, never a live WMI enumerator or COM object.
        int? Set(int value)
        {
            byte level = levels.OrderBy(candidate => Math.Abs(candidate - value)).First();
            using var methods = new ManagementObject(path);
            using var input = methods.GetMethodParameters(Setter);
            input["Timeout"] = 0u;
            input["Brightness"] = level;
            using var output = methods.InvokeMethod(Setter, input, null);
            return output?["ReturnValue"] is uint status && status == 0 ? level : null;
        }

        return new BrightnessDevice(target, current, Set);
    }

    private static bool Matches(string name, string pnpId)
    {
        if (name.Equals(pnpId, StringComparison.OrdinalIgnoreCase))
            return true;
        return name.StartsWith(pnpId + "_", StringComparison.OrdinalIgnoreCase) && name.Length > pnpId.Length + 1 &&
            name.Skip(pnpId.Length + 1).All(c => c is >= '0' and <= '9');
    }
}
