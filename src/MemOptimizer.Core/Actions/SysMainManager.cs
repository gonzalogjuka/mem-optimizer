using System.Diagnostics;
using System.ServiceProcess;
using MemOptimizer.Core.Native;
using MemOptimizer.Core.Probes;

namespace MemOptimizer.Core.Actions;

/// <summary>SysMain (formerly Superfetch) preloads frequently used programs into otherwise idle RAM.</summary>
public static class SysMainManager
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(30);

    public static ActionResult Set(bool enable, bool dryRun)
    {
        string action = enable ? "sysmain-on" : "sysmain-off";
        var state = SysMainProbe.Collect();
        if (state == ServiceState.Missing)
            return ActionLog.Record(action, dryRun, new ActionResult(false, "El servicio SysMain no existe en este sistema."));

        string current = StateName(state);
        if (enable && state == ServiceState.Running || !enable && state == ServiceState.Disabled)
            return ActionLog.Record(action, dryRun, new ActionResult(true, $"SysMain ya está {current}."));

        if (dryRun)
        {
            return ActionLog.Record(action, dryRun, new ActionResult(true,
                $"[simulación] SysMain pasaría de {current} a {(enable ? "automático e iniciado" : "deshabilitado y detenido")}. Requiere administrador."));
        }
        if (!Elevation.IsElevated)
            return ActionLog.Record(action, dryRun, new ActionResult(false, "Requiere ejecutar como administrador."));

        var error = SystemTool.Run(SystemTool.Path("sc.exe"), "config", SysMainProbe.ServiceName, "start=", enable ? "auto" : "disabled");
        if (error is not null)
            return ActionLog.Record(action, dryRun, new ActionResult(false, error));

        try
        {
            using var service = new ServiceController(SysMainProbe.ServiceName);
            if (enable && service.Status != ServiceControllerStatus.Running)
            {
                service.Start();
                service.WaitForStatus(ServiceControllerStatus.Running, Wait);
            }
            else if (!enable && service.Status != ServiceControllerStatus.Stopped)
            {
                service.Stop();
                service.WaitForStatus(ServiceControllerStatus.Stopped, Wait);
            }
        }
        catch (Exception e) when (e is InvalidOperationException or System.ServiceProcess.TimeoutException)
        {
            return ActionLog.Record(action, dryRun, new ActionResult(false, $"Tipo de inicio cambiado, pero el servicio no respondió: {e.Message}"));
        }

        return ActionLog.Record(action, dryRun, new ActionResult(true,
            $"SysMain {(enable ? "activado e iniciado" : "deshabilitado y detenido")} (antes estaba {current}). " +
            $"Para deshacer: mem-optimizer sysmain {(enable ? "off" : "on")}"));
    }

    public static string StateName(ServiceState state) => state switch
    {
        ServiceState.Running => "en ejecución",
        ServiceState.Stopped => "detenido",
        ServiceState.Disabled => "deshabilitado",
        ServiceState.Missing => "no instalado",
        _ => "desconocido",
    };
}

/// <summary>Schedules the built-in Windows Memory Diagnostic (runs on the next reboot, before Windows loads).</summary>
public static class MemoryTest
{
    public static ActionResult Schedule(bool dryRun)
    {
        const string action = "memtest";
        if (dryRun)
        {
            return ActionLog.Record(action, dryRun, new ActionResult(true,
                "[simulación] Se abriría el Diagnóstico de memoria de Windows para programar el test en el próximo reinicio."));
        }

        // MdSched.exe elevates itself through UAC and asks "restart now / next time".
        Process.Start(new ProcessStartInfo(SystemTool.Path("MdSched.exe")) { UseShellExecute = true })?.Dispose();
        return ActionLog.Record(action, dryRun, new ActionResult(true,
            "Abierto el Diagnóstico de memoria de Windows: elige reiniciar ahora o en el próximo inicio. " +
            "El test tarda 10-20 minutos y su resultado aparecerá en 'mem-optimizer scan'."));
    }
}
