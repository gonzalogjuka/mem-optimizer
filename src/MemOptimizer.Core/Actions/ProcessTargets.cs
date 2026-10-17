using System.Diagnostics;

namespace MemOptimizer.Core.Actions;

/// <summary>Resolves a user-supplied "pid or name" to processes, shared by per-process actions.</summary>
public static class ProcessTargets
{
    /// <summary>System processes no action ever touches: no benefit and real risk of stutter.</summary>
    public static readonly IReadOnlySet<string> ProtectedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "Idle", "System", "Registry", "Memory Compression", "smss", "csrss", "wininit", "winlogon",
        "services", "lsass", "LsaIso", "fontdrvhost", "dwm", "audiodg",
    };

    /// <summary>Caller owns (disposes) the returned processes.</summary>
    public static List<Process> Resolve(string target)
    {
        if (int.TryParse(target, out int pid))
        {
            try
            {
                return [Process.GetProcessById(pid)];
            }
            catch (ArgumentException)
            {
                return [];
            }
        }
        string name = target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? target[..^4] : target;
        return [.. Process.GetProcessesByName(name)];
    }
}
