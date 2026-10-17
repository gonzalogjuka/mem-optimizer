namespace MemOptimizer.Core;

public static class ByteSize
{
    public const ulong MiB = 1024UL * 1024;
    public const ulong GiB = 1024UL * MiB;

    /// <summary>Binary units with Windows-style labels ("GB" meaning GiB), as Task Manager shows them.</summary>
    public static string Format(ulong bytes) => bytes switch
    {
        >= GiB => $"{bytes / (double)GiB:0.0} GB",
        >= MiB => $"{bytes / (double)MiB:0} MB",
        >= 1024 => $"{bytes / 1024.0:0} KB",
        _ => $"{bytes} B",
    };

    public static string Percent(double fraction) => $"{fraction * 100:0}%";
}
