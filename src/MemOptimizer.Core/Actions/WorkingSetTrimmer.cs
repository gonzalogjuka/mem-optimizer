using System.Diagnostics;
using System.Runtime.InteropServices;
using MemOptimizer.Core.Native;
using static MemOptimizer.Core.ByteSize;

namespace MemOptimizer.Core.Actions;

/// <summary>
/// Calls EmptyWorkingSet on processes. Pages move to the standby/modified lists and fault back in if used
/// again, so this only helps for idle programs hogging RAM.
/// </summary>
public static class WorkingSetTrimmer
{
    private readonly record struct Totals(ulong Before, ulong After, int Trimmed, List<string> Failures);

    public static ActionResult Trim(string target, bool dryRun)
    {
        const string action = "trim";
        var processes = ProcessTargets.Resolve(target);
        if (processes.Count == 0)
            return ActionLog.Record(action, dryRun, new ActionResult(false, $"No hay ningún proceso '{target}'."));

        try
        {
            var allowed = processes.Where(p => !ProcessTargets.ProtectedNames.Contains(p.ProcessName)).ToList();
            if (allowed.Count == 0)
                return ActionLog.Record(action, dryRun, new ActionResult(false, $"'{target}' es un proceso del sistema protegido; no se recorta."));

            var t = TrimEach(allowed, dryRun);
            string name = allowed[0].ProcessName;
            string message = dryRun
                ? $"[simulación] Se recortarían {t.Trimmed} proceso(s) '{name}' con {Format(t.Before)} en RAM."
                : $"Recortados {t.Trimmed} proceso(s) '{name}': en RAM {Format(t.Before)} → {Format(t.After)}. " +
                  "Si el programa vuelve a usar esa memoria, se recarga (puede notarse un breve retardo).";
            if (t.Failures.Count > 0)
                message += $" Sin acceso a {t.Failures.Count} (prueba como administrador): {string.Join(", ", t.Failures)}.";
            return ActionLog.Record(action, dryRun, new ActionResult(t.Trimmed > 0, message));
        }
        finally
        {
            foreach (var p in processes)
                p.Dispose();
        }
    }

    /// <summary>Every process except the protected system ones.</summary>
    public static ActionResult TrimAll(bool dryRun)
    {
        const string action = "trim-all";
        var processes = Process.GetProcesses();
        try
        {
            var allowed = processes.Where(p => !ProcessTargets.ProtectedNames.Contains(p.ProcessName)).ToList();
            var t = TrimEach(allowed, dryRun);
            string message = dryRun
                ? $"[simulación] Se recortarían {t.Trimmed} programas con {Format(t.Before)} en RAM."
                : $"Recortados {t.Trimmed} programas: en RAM {Format(t.Before)} → {Format(t.After)}. " +
                  "Lo que vuelvan a usar se recarga solo (puede notarse un breve retardo al volver a cada programa).";
            if (t.Failures.Count > 0)
            {
                message += Elevation.IsElevated
                    ? $" {t.Failures.Count} protegidos por Windows no se tocaron."
                    : $" {t.Failures.Count} de otros usuarios o del sistema no se tocaron (como administrador sí).";
            }
            return ActionLog.Record(action, dryRun, new ActionResult(t.Trimmed > 0, message));
        }
        finally
        {
            foreach (var p in processes)
                p.Dispose();
        }
    }

    private static Totals TrimEach(IEnumerable<Process> processes, bool dryRun)
    {
        ulong before = 0, after = 0;
        int trimmed = 0;
        var failures = new List<string>();
        foreach (var p in processes)
        {
            try
            {
                ulong ws = (ulong)p.WorkingSet64;
                before += ws;
                if (dryRun)
                {
                    trimmed++;
                    continue;
                }

                using var handle = NativeMethods.OpenProcess(
                    NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION | NativeMethods.PROCESS_SET_QUOTA, false, p.Id);
                if (handle.IsInvalid || !NativeMethods.EmptyWorkingSet(handle))
                {
                    failures.Add($"{p.ProcessName} ({p.Id}): error {Marshal.GetLastWin32Error()}");
                    after += ws;
                    continue;
                }
                p.Refresh();
                after += (ulong)p.WorkingSet64;
                trimmed++;
            }
            catch (InvalidOperationException)
            {
                // Exited meanwhile.
            }
        }
        return new Totals(before, after, trimmed, failures);
    }
}
