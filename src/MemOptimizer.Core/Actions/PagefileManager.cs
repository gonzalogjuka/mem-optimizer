using System.Text.Json;
using System.Text.RegularExpressions;
using MemOptimizer.Core.Native;
using MemOptimizer.Core.Probes;
using Microsoft.Win32;

namespace MemOptimizer.Core.Actions;

public sealed record PagefileBackup(DateTimeOffset CreatedAt, string[] PagingFiles);

/// <summary>
/// Edits the same registry value as System Properties → Virtual memory. Every change saves the previous value
/// to a JSON backup first, which <see cref="Restore"/> writes back.
/// </summary>
public static partial class PagefileManager
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static ActionResult SetSystemManaged(bool dryRun)
    {
        const string action = "pagefile-auto";
        var current = PagefileConfig.ReadRegistry();
        if (PagefileConfig.Parse(current).AutomaticManaged)
            return ActionLog.Record(action, dryRun, new ActionResult(true, "El archivo de paginación ya está administrado por Windows."));

        string currentText = current.Length == 0 ? "(desactivado)" : string.Join("; ", current);
        if (dryRun)
        {
            return ActionLog.Record(action, dryRun, new ActionResult(true,
                $"[simulación] Se guardaría una copia de la configuración actual ({currentText}) y se pasaría a " +
                "'administrado por el sistema'. Requiere administrador y reiniciar."));
        }
        if (!Elevation.IsElevated)
            return ActionLog.Record(action, dryRun, new ActionResult(false, "Requiere ejecutar como administrador."));

        string backup = SaveBackup(current);
        Write([PagefileConfig.SystemManagedEntry]);
        return ActionLog.Record(action, dryRun, new ActionResult(true,
            $"Archivo de paginación administrado por Windows. Configuración anterior ({currentText}) guardada en {backup}. " +
            $"Reinicia para aplicarlo. Para deshacer: mem-optimizer pagefile restore \"{backup}\"",
            RebootRequired: true));
    }

    public static ActionResult Restore(string backupFile, bool dryRun)
    {
        const string action = "pagefile-restore";
        PagefileBackup? backup;
        try
        {
            backup = JsonSerializer.Deserialize<PagefileBackup>(File.ReadAllText(backupFile), Json);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return ActionLog.Record(action, dryRun, new ActionResult(false, $"No se pudo leer la copia: {e.Message}"));
        }

        if (backup?.PagingFiles is null || !IsValid(backup.PagingFiles))
            return ActionLog.Record(action, dryRun, new ActionResult(false, "La copia no tiene un formato válido; no se modifica nada."));

        string text = backup.PagingFiles.Length == 0 ? "(desactivado)" : string.Join("; ", backup.PagingFiles);
        if (dryRun)
            return ActionLog.Record(action, dryRun, new ActionResult(true, $"[simulación] Se restauraría: {text}. Requiere administrador y reiniciar."));
        if (!Elevation.IsElevated)
            return ActionLog.Record(action, dryRun, new ActionResult(false, "Requiere ejecutar como administrador."));

        string safety = SaveBackup(PagefileConfig.ReadRegistry());
        Write(backup.PagingFiles);
        return ActionLog.Record(action, dryRun, new ActionResult(true,
            $"Restaurado: {text}. La configuración que había se guardó en {safety}. Reinicia para aplicarlo.",
            RebootRequired: true));
    }

    /// <summary>Accepts only entries Windows itself writes: <c>X:\...pagefile.sys</c> with optional sizes in MB.</summary>
    public static bool IsValid(IEnumerable<string> entries) => entries.All(e => EntryPattern().IsMatch(e));

    private static string SaveBackup(string[] current)
    {
        Directory.CreateDirectory(AppPaths.BackupDir);
        string path = Path.Combine(AppPaths.BackupDir, $"pagefile-{DateTime.Now:yyyyMMdd-HHmmss-fff}.json");
        File.WriteAllText(path, JsonSerializer.Serialize(new PagefileBackup(DateTimeOffset.Now, current), Json));
        return path;
    }

    private static void Write(string[] entries)
    {
        using var key = Registry.LocalMachine.OpenSubKey(PagefileConfig.RegistryKey, writable: true)
            ?? throw new InvalidOperationException("No existe la clave de registro de Memory Management.");
        key.SetValue(PagefileConfig.RegistryValue, entries, RegistryValueKind.MultiString);
    }

    [GeneratedRegex(@"^[A-Za-z?]:\\(?:[^\\/:*?""<>|\s]+\\)*pagefile\.sys(?:\s+\d{1,7}\s+\d{1,7})?$", RegexOptions.IgnoreCase)]
    private static partial Regex EntryPattern();
}
