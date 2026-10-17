namespace MemOptimizer.Core;

public static class MemoryTypes
{
    /// <summary>SMBIOS 3.x "Memory Device Type" values as exposed by Win32_PhysicalMemory.SMBIOSMemoryType.</summary>
    public static string Name(uint smbiosType) => smbiosType switch
    {
        20 => "DDR",
        21 => "DDR2",
        24 => "DDR3",
        26 => "DDR4",
        27 => "LPDDR",
        28 => "LPDDR2",
        29 => "LPDDR3",
        30 => "LPDDR4",
        34 => "DDR5",
        35 => "LPDDR5",
        _ => "RAM",
    };
}
