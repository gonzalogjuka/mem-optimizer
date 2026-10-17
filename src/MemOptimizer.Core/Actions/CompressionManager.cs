using MemOptimizer.Core.Native;
using MemOptimizer.Core.Probes;

namespace MemOptimizer.Core.Actions;

/// <summary>Toggles memory compression through the built-in MMAgent cmdlets. Reverse with the opposite call.</summary>
public static class CompressionManager
{
    public static ActionResult Set(bool enable, bool dryRun)
    {
        string action = enable ? "compression-on" : "compression-off";
        string cmdlet = enable ? "Enable-MMAgent" : "Disable-MMAgent";
        string current = CompressionProbe.Collect() == CompressionState.Enabled ? "activada" : "desactivada";

        if (dryRun)
        {
            return ActionLog.Record(action, dryRun, new ActionResult(true,
                $"[simulación] Se ejecutaría '{cmdlet} -MemoryCompression' (ahora está {current}). Requiere administrador y reiniciar."));
        }
        if (!Elevation.IsElevated)
            return ActionLog.Record(action, dryRun, new ActionResult(false, "Requiere ejecutar como administrador."));

        var error = SystemTool.Run(SystemTool.PowerShell, "-NoProfile", "-NonInteractive", "-Command", $"{cmdlet} -MemoryCompression -ErrorAction Stop");
        if (error is not null)
            return ActionLog.Record(action, dryRun, new ActionResult(false, error));

        string undo = enable ? "compression off" : "compression on";
        return ActionLog.Record(action, dryRun, new ActionResult(true,
            $"Compresión de memoria {(enable ? "activada" : "desactivada")} (antes estaba {current}). " +
            $"Reinicia para aplicarlo. Para deshacer: mem-optimizer {undo}",
            RebootRequired: true));
    }
}
