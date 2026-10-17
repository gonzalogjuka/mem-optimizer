using MemOptimizer.Core.Native;
using MemOptimizer.Core.Probes;
using Microsoft.Win32;

namespace MemOptimizer.Core.Actions;

/// <summary>Enables/disables startup entries exactly like Task Manager's Startup tab: only the approval flag changes.</summary>
public static class StartupManager
{
    public static ActionResult SetEnabled(string name, bool enable, bool dryRun)
    {
        string action = enable ? "startup-enable" : "startup-disable";
        var matches = StartupProbe.Collect([])
            .Where(e => e.Name.Equals(name, StringComparison.OrdinalIgnoreCase)
                        || (e.Source == StartupSource.Folder && Path.GetFileNameWithoutExtension(e.Name).Equals(name, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        if (matches.Count == 0)
            return ActionLog.Record(action, dryRun, new ActionResult(false, $"No hay ningún programa de inicio llamado '{name}'. Usa 'mem-optimizer startup list'."));
        if (matches.Count > 1)
        {
            return ActionLog.Record(action, dryRun, new ActionResult(false,
                $"'{name}' es ambiguo: aparece en {string.Join(", ", matches.Select(Where))}."));
        }

        var entry = matches[0];
        string verb = enable ? "activado" : "desactivado";
        if (entry.Enabled == enable)
            return ActionLog.Record(action, dryRun, new ActionResult(true, $"'{entry.Name}' ya estaba {verb} al inicio."));

        bool needsAdmin = entry.Scope == StartupScope.Machine;
        if (dryRun)
        {
            return ActionLog.Record(action, dryRun, new ActionResult(true,
                $"[simulación] '{entry.Name}' ({Where(entry)}) quedaría {verb} al inicio.{(needsAdmin ? " Requiere administrador." : "")}"));
        }
        if (needsAdmin && !Elevation.IsElevated)
            return ActionLog.Record(action, dryRun, new ActionResult(false, $"'{entry.Name}' es de todos los usuarios: requiere ejecutar como administrador."));

        using (var key = StartupConfig.Hive(entry.Scope).CreateSubKey(StartupConfig.ApprovedKey(entry.Source), writable: true))
            key.SetValue(entry.Name, StartupConfig.ApprovalValue(enable, DateTime.UtcNow), RegistryValueKind.Binary);

        string undo = enable ? "disable" : "enable";
        return ActionLog.Record(action, dryRun, new ActionResult(true,
            $"'{entry.Name}' {verb} al inicio desde el próximo inicio de sesión. No se ha borrado nada. " +
            $"Para deshacer: mem-optimizer startup {undo} \"{entry.Name}\""));
    }

    public static string Where(StartupEntry e) => (e.Scope, e.Source) switch
    {
        (StartupScope.User, StartupSource.Folder) => "carpeta Inicio del usuario",
        (StartupScope.Machine, StartupSource.Folder) => "carpeta Inicio de todos los usuarios",
        (StartupScope.User, _) => "registro del usuario",
        _ => "registro del equipo",
    };
}
