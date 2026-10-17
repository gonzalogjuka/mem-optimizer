using System.Globalization;
using System.Management;

namespace MemOptimizer.Core.Probes;

/// <summary>Materializes WMI rows into dictionaries so COM objects are released immediately.</summary>
internal static class Wmi
{
    internal static List<Dictionary<string, object?>> Query(string wql, string scope = @"root\cimv2")
    {
        var rows = new List<Dictionary<string, object?>>();
        using var searcher = new ManagementObjectSearcher(scope, wql);
        using var results = searcher.Get();
        foreach (ManagementBaseObject obj in results)
        {
            using (obj)
            {
                var row = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                foreach (PropertyData p in obj.Properties)
                    row[p.Name] = p.Value;
                rows.Add(row);
            }
        }
        return rows;
    }

    internal static ulong U64(this Dictionary<string, object?> row, string key) =>
        row.TryGetValue(key, out var v) && v is IConvertible c ? Convert.ToUInt64(c, CultureInfo.InvariantCulture) : 0;

    internal static uint U32(this Dictionary<string, object?> row, string key) =>
        row.TryGetValue(key, out var v) && v is IConvertible c ? Convert.ToUInt32(c, CultureInfo.InvariantCulture) : 0;

    internal static string Str(this Dictionary<string, object?> row, string key) =>
        row.TryGetValue(key, out var v) && v is not null ? v.ToString()!.Trim() : "";
}
