using MemOptimizer.Core.Native;
using MemOptimizer.Core.Probes;
using static MemOptimizer.Core.ByteSize;

namespace MemOptimizer.Core.Actions;

/// <summary>
/// Empties the standby (file cache) list, as RAMMap's "Empty Standby List" does. It frees nothing that was in
/// use; Windows refills the cache over time. Only useful when a program stutters while cache is being repurposed.
/// </summary>
public static class StandbyPurger
{
    private const string Privilege = "SeProfileSingleProcessPrivilege";
    private const ulong NegligibleBytes = 64 * MiB;

    public static ActionResult Purge(bool lowPriorityOnly, bool dryRun)
    {
        string action = lowPriorityOnly ? "purge-standby-low" : "purge-standby";
        string what = lowPriorityOnly ? "la parte de baja prioridad de la caché standby" : "toda la caché standby";
        var before = MemoryProbe.Collect();

        if (dryRun)
        {
            return ActionLog.Record(action, dryRun, new ActionResult(true,
                $"[simulación] Se vaciaría {what} (standby actual: {Format(before.StandbyBytes)}). Requiere administrador."));
        }
        if (!Elevation.IsElevated)
            return ActionLog.Record(action, dryRun, new ActionResult(false, "Requiere ejecutar como administrador."));
        if (!Privileges.TryEnable(Privilege, out var error))
            return ActionLog.Record(action, dryRun, new ActionResult(false, error));

        int command = lowPriorityOnly ? NativeMethods.MemoryPurgeLowPriorityStandbyList : NativeMethods.MemoryPurgeStandbyList;
        int status = NativeMethods.NtSetSystemInformation(NativeMethods.SystemMemoryListInformation, ref command, sizeof(int));
        if (status != 0)
            return ActionLog.Record(action, dryRun, new ActionResult(false, $"Windows rechazó la operación (NTSTATUS 0x{status:X8})."));

        var after = MemoryProbe.Collect();
        ulong freed = before.StandbyBytes > after.StandbyBytes ? before.StandbyBytes - after.StandbyBytes : 0;
        string note = lowPriorityOnly && freed < NegligibleBytes
            ? "Casi no había caché de baja prioridad: la mayor parte es de prioridad normal (archivos que usas a menudo). " +
              "Es lo sano; para vaciarla entera usa --all."
            : "Windows volverá a llenar la caché con el uso normal; es lo esperado.";
        return ActionLog.Record(action, dryRun, new ActionResult(true,
            $"Vaciada {what}. Standby: {Format(before.StandbyBytes)} → {Format(after.StandbyBytes)}; " +
            $"libre: {Format(before.FreeAndZeroBytes)} → {Format(after.FreeAndZeroBytes)}. {note}"));
    }
}
