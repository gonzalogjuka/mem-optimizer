using System.Runtime.InteropServices;
using MemOptimizer.Core.Native;
using static MemOptimizer.Core.ByteSize;

namespace MemOptimizer.Core.Actions;

/// <summary>
/// Asks the memory manager to merge identical physical pages (copy-on-write), the same pass Windows runs
/// periodically on its own. Nothing is evicted, so there is no reload penalty afterwards.
/// </summary>
public static class MemoryCombiner
{
    private const string Privilege = "SeProfileSingleProcessPrivilege";

    public static ActionResult Combine(bool dryRun)
    {
        const string action = "combine";
        if (dryRun)
        {
            return ActionLog.Record(action, dryRun, new ActionResult(true,
                "[simulación] Se combinarían las páginas de memoria idénticas. Requiere administrador; tarda unos segundos."));
        }
        if (!Elevation.IsElevated)
            return ActionLog.Record(action, dryRun, new ActionResult(false, "Requiere ejecutar como administrador."));
        if (!Privileges.TryEnable(Privilege, out var error))
            return ActionLog.Record(action, dryRun, new ActionResult(false, error));

        var info = new NativeMethods.MEMORY_COMBINE_INFORMATION_EX();
        int status = NativeMethods.NtSetSystemInformation(
            NativeMethods.SystemCombinePhysicalMemoryInformation, ref info, Marshal.SizeOf<NativeMethods.MEMORY_COMBINE_INFORMATION_EX>());
        if (status != 0)
            return ActionLog.Record(action, dryRun, new ActionResult(false, $"Windows rechazó la operación (NTSTATUS 0x{status:X8})."));

        ulong pages = info.PagesCombined;
        ulong bytes = pages * (ulong)Environment.SystemPageSize;
        return ActionLog.Record(action, dryRun, new ActionResult(true,
            pages == 0
                ? "No había páginas idénticas que combinar: Windows ya lo había hecho recientemente."
                : $"Combinadas {pages:N0} páginas idénticas: {Format(bytes)} de RAM ahorrados sin sacar nada de memoria."));
    }
}
