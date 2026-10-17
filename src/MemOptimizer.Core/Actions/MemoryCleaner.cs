using System.Runtime.InteropServices;
using MemOptimizer.Core.Native;
using MemOptimizer.Core.Probes;
using static MemOptimizer.Core.ByteSize;

namespace MemOptimizer.Core.Actions;

/// <summary>
/// Immediate memory-list operations (the ones RAMMap/Mem Reduct expose) and a one-shot "free everything"
/// that chains them. None changes configuration: Windows refills caches with normal use.
/// </summary>
public static class MemoryCleaner
{
    private const string ProfilePrivilege = "SeProfileSingleProcessPrivilege";
    private const string QuotaPrivilege = "SeIncreaseQuotaPrivilege";

    /// <summary>Writes dirty pages to disk; they move to standby, so a later purge can free them.</summary>
    public static ActionResult FlushModified(bool dryRun)
    {
        const string action = "flush-modified";
        var before = MemoryProbe.Collect();
        if (dryRun)
        {
            return ActionLog.Record(action, dryRun, new ActionResult(true,
                $"[simulación] Se escribiría a disco la memoria modificada ({Format(before.ModifiedBytes)}). Requiere administrador."));
        }
        if (Denied(action, ProfilePrivilege) is { } denied)
            return denied;

        int command = NativeMethods.MemoryFlushModifiedList;
        int status = NativeMethods.NtSetSystemInformation(NativeMethods.SystemMemoryListInformation, ref command, sizeof(int));
        if (status != 0)
            return ActionLog.Record(action, dryRun, new ActionResult(false, $"Windows rechazó la operación (NTSTATUS 0x{status:X8})."));

        var after = MemoryProbe.Collect();
        return ActionLog.Record(action, dryRun, new ActionResult(true,
            $"Memoria modificada escrita a disco: {Format(before.ModifiedBytes)} → {Format(after.ModifiedBytes)}. " +
            "Esas páginas pasan a la caché standby y ya se pueden liberar al instante."));
    }

    /// <summary>Empties the system file cache working set; its pages move to standby.</summary>
    public static ActionResult FlushFileCache(bool dryRun)
    {
        const string action = "flush-filecache";
        ulong before = FileCacheBytes();
        if (dryRun)
        {
            return ActionLog.Record(action, dryRun, new ActionResult(true,
                $"[simulación] Se vaciaría la caché de archivos del sistema ({Format(before)}). Requiere administrador."));
        }
        if (Denied(action, QuotaPrivilege) is { } denied)
            return denied;

        if (!NativeMethods.SetSystemFileCacheSize(nuint.MaxValue, nuint.MaxValue, 0))
            return ActionLog.Record(action, dryRun, new ActionResult(false, $"Windows rechazó la operación (error {Marshal.GetLastWin32Error()})."));

        return ActionLog.Record(action, dryRun, new ActionResult(true,
            $"Caché de archivos del sistema vaciada: {Format(before)} → {Format(FileCacheBytes())}. Sus páginas pasan a la caché standby."));
    }

    /// <summary>
    /// Combine pages → trim every program → flush file cache → flush modified → purge all standby.
    /// Order matters: each step moves pages to the lists the next one frees.
    /// </summary>
    public static ActionResult FreeAll(bool dryRun)
    {
        const string action = "free-all";
        if (!dryRun && !Elevation.IsElevated)
            return ActionLog.Record(action, dryRun, new ActionResult(false, "Requiere ejecutar como administrador."));

        var before = MemoryProbe.Collect();
        ActionResult[] steps =
        [
            MemoryCombiner.Combine(dryRun),
            WorkingSetTrimmer.TrimAll(dryRun),
            FlushFileCache(dryRun),
            FlushModified(dryRun),
            StandbyPurger.Purge(lowPriorityOnly: false, dryRun),
        ];
        var after = MemoryProbe.Collect();

        string summary = dryRun
            ? $"[simulación] Liberación completa. Ahora: libre {Format(before.FreeAndZeroBytes)}, disponible {Format(before.AvailableBytes)}."
            : $"Liberación completa: libre {Format(before.FreeAndZeroBytes)} → {Format(after.FreeAndZeroBytes)}; " +
              $"en uso {Format(before.UsedBytes)} → {Format(after.UsedBytes)}. " +
              "Los programas recargarán del disco lo que vuelvan a usar.";
        string details = string.Join(Environment.NewLine, steps.Select(s => $"{(s.Success ? "✔" : "✘")} {s.Message}"));
        return ActionLog.Record(action, dryRun, new ActionResult(steps.All(s => s.Success), summary + Environment.NewLine + Environment.NewLine + details));
    }

    private static ActionResult? Denied(string action, string privilege)
    {
        if (!Elevation.IsElevated)
            return ActionLog.Record(action, false, new ActionResult(false, "Requiere ejecutar como administrador."));
        return Privileges.TryEnable(privilege, out var error) ? null : ActionLog.Record(action, false, new ActionResult(false, error));
    }

    private static ulong FileCacheBytes()
    {
        int status = NativeMethods.NtQuerySystemInformation(NativeMethods.SystemFileCacheInformation,
            out var info, Marshal.SizeOf<NativeMethods.SYSTEM_FILECACHE_INFORMATION>(), out _);
        return status == 0 ? info.CurrentSize : 0;
    }
}
