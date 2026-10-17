using System.Runtime.InteropServices;
using MemOptimizer.Core.Native;

namespace MemOptimizer.Core.Actions;

/// <summary>Values of MEMORY_PRIORITY_* (Windows 8+).</summary>
public enum MemoryPriority : uint { VeryLow = 1, Low = 2, Medium = 3, BelowNormal = 4, Normal = 5 }

/// <summary>
/// Sets a process's page priority. When RAM runs short, Windows repurposes low-priority pages first, so lowering
/// background apps (launchers, chat) protects the memory of the program in the foreground. Lasts until the process exits.
/// </summary>
public static class MemoryPriorityManager
{
    public static readonly IReadOnlyDictionary<string, MemoryPriority> Names = new Dictionary<string, MemoryPriority>(StringComparer.OrdinalIgnoreCase)
    {
        ["muy-baja"] = MemoryPriority.VeryLow,
        ["baja"] = MemoryPriority.Low,
        ["media"] = MemoryPriority.Medium,
        ["inferior"] = MemoryPriority.BelowNormal,
        ["normal"] = MemoryPriority.Normal,
    };

    public static string Name(MemoryPriority priority) => Names.First(kv => kv.Value == priority).Key;

    public static ActionResult Set(string target, MemoryPriority priority, bool dryRun)
    {
        const string action = "priority";
        var processes = ProcessTargets.Resolve(target);
        if (processes.Count == 0)
            return ActionLog.Record(action, dryRun, new ActionResult(false, $"No hay ningún proceso '{target}'."));

        try
        {
            var allowed = processes.Where(p => !ProcessTargets.ProtectedNames.Contains(p.ProcessName)).ToList();
            if (allowed.Count == 0)
                return ActionLog.Record(action, dryRun, new ActionResult(false, $"'{target}' es un proceso del sistema protegido; no se modifica."));

            string name = allowed[0].ProcessName;
            if (dryRun)
            {
                return ActionLog.Record(action, dryRun, new ActionResult(true,
                    $"[simulación] Se pondría la prioridad de memoria '{Name(priority)}' a {allowed.Count} proceso(s) '{name}'."));
            }

            int changed = 0;
            var previous = new HashSet<string>();
            var failures = new List<string>();
            foreach (var p in allowed)
            {
                using var handle = NativeMethods.OpenProcess(
                    NativeMethods.PROCESS_SET_INFORMATION | NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION, false, p.Id);
                uint size = (uint)Marshal.SizeOf<NativeMethods.MEMORY_PRIORITY_INFORMATION>();
                if (!handle.IsInvalid && NativeMethods.GetProcessInformation(handle, NativeMethods.ProcessMemoryPriority, out var old, size)
                    && Enum.IsDefined((MemoryPriority)old.MemoryPriority))
                {
                    previous.Add(Name((MemoryPriority)old.MemoryPriority));
                }

                var info = new NativeMethods.MEMORY_PRIORITY_INFORMATION { MemoryPriority = (uint)priority };
                if (handle.IsInvalid || !NativeMethods.SetProcessInformation(handle, NativeMethods.ProcessMemoryPriority, ref info, size))
                {
                    failures.Add($"{p.Id}: error {Marshal.GetLastWin32Error()}");
                    continue;
                }
                changed++;
            }

            string message = $"Prioridad de memoria '{Name(priority)}' aplicada a {changed} proceso(s) '{name}'" +
                (previous.Count > 0 ? $" (antes: {string.Join("/", previous)})." : ".") +
                " Dura hasta que el programa se cierre." +
                (priority != MemoryPriority.Normal ? $" Para deshacer: mem-optimizer priority {target} normal" : "");
            if (failures.Count > 0)
                message += $" Sin acceso a {failures.Count} (prueba como administrador): {string.Join(", ", failures)}.";
            return ActionLog.Record(action, dryRun, new ActionResult(changed > 0, message));
        }
        finally
        {
            foreach (var p in processes)
                p.Dispose();
        }
    }
}
