using System.Globalization;
using Microsoft.Win32;

namespace MemOptimizer.Core.Probes;

/// <summary>Parses the HKLM ...\Memory Management\PagingFiles REG_MULTI_SZ value.</summary>
public static class PagefileConfig
{
    public const string RegistryKey = @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management";
    public const string RegistryValue = "PagingFiles";

    /// <summary>Value Windows writes for "Automatically manage paging file size for all drives".</summary>
    public const string SystemManagedEntry = @"?:\pagefile.sys";

    /// <summary>Entries look like <c>c:\pagefile.sys 24576 49152</c>, <c>c:\pagefile.sys 0 0</c> or <c>?:\pagefile.sys</c>.</summary>
    public static (bool AutomaticManaged, List<PagefileSetting> Settings) Parse(IEnumerable<string> entries)
    {
        bool automatic = false;
        var settings = new List<PagefileSetting>();
        foreach (var raw in entries)
        {
            var parts = raw.Split(' ', '\t', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length == 0)
                continue;

            uint initial = 0, maximum = 0;
            int pathParts = parts.Length;
            if (parts.Length >= 3
                && uint.TryParse(parts[^2], NumberStyles.None, CultureInfo.InvariantCulture, out var i)
                && uint.TryParse(parts[^1], NumberStyles.None, CultureInfo.InvariantCulture, out var m))
            {
                (initial, maximum, pathParts) = (i, m, parts.Length - 2);
            }

            string path = string.Join(' ', parts.Take(pathParts));
            if (path.StartsWith("?:", StringComparison.Ordinal))
                automatic = true;
            settings.Add(new PagefileSetting(path, initial, maximum));
        }
        return (automatic, settings);
    }

    public static string[] ReadRegistry()
    {
        using var key = Registry.LocalMachine.OpenSubKey(RegistryKey);
        return key?.GetValue(RegistryValue) as string[] ?? [];
    }
}

public static class PagefileProbe
{
    public static PagefileInfo Collect()
    {
        var (automatic, settings) = PagefileConfig.Parse(PagefileConfig.ReadRegistry());
        var files = Wmi.Query("SELECT Name, AllocatedBaseSize, CurrentUsage, PeakUsage FROM Win32_PageFileUsage")
            .Select(r => new PagefileUsage(
                r.Str("Name"),
                r.U64("AllocatedBaseSize") * ByteSize.MiB,
                r.U64("CurrentUsage") * ByteSize.MiB,
                r.U64("PeakUsage") * ByteSize.MiB))
            .ToList();
        return new PagefileInfo(automatic, settings, files);
    }
}
