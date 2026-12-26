using System.Globalization;
using System.Text;
using MemOptimizer.Core;
using MemOptimizer.Core.Actions;
using MemOptimizer.Core.Analysis;
using MemOptimizer.Core.Native;
using MemOptimizer.Core.Probes;
using static MemOptimizer.Core.ByteSize;

// Has to go first: it decides where Console writes.
bool elevatedCopy = ElevatedConsole.TryJoinCaller(ref args);
Console.OutputEncoding = Encoding.UTF8;
return Cli.Run(args, elevatedCopy);

internal static class Cli
{
    private const int ExitOk = 0, ExitFailed = 1, ExitUsage = 2;

    private const string Usage = """
        mem-optimizer — diagnóstico y optimización segura de memoria para Windows x64

        Uso:
          mem-optimizer scan [--json] [--leaks <segundos>] [--interval <segundos>]
              Analiza hardware y sistema. --leaks muestrea los procesos durante N segundos
              (cada --interval, por defecto 5) para detectar fugas de memoria.

          mem-optimizer free [--dry-run]
              Libera toda la RAM posible ahora: combina páginas, recorta todos los programas, vacía la caché
              de archivos, escribe la memoria modificada y vacía la caché standby.

          mem-optimizer purge-standby [--all] [--dry-run]
              Vacía la caché standby de baja prioridad (--all: toda).

          mem-optimizer flush-modified [--dry-run]
              Escribe a disco la memoria modificada para que se pueda liberar al instante.

          mem-optimizer flush-filecache [--dry-run]
              Vacía la caché de archivos del sistema (pasa a standby).

          mem-optimizer trim <pid|nombre>|--all [--dry-run]
              Recorta el working set de un proceso concreto (p. ej. "chrome") o de todos (--all).

          mem-optimizer pagefile auto [--dry-run]
          mem-optimizer pagefile restore <copia.json> [--dry-run]
              Archivo de paginación administrado por Windows, guardando antes una copia.

          mem-optimizer compression on|off [--dry-run]
              Activa o desactiva la compresión de memoria.

          mem-optimizer combine [--dry-run]
              Combina páginas de memoria idénticas (no saca nada de la RAM).

          mem-optimizer priority <pid|nombre> <muy-baja|baja|media|inferior|normal> [--dry-run]
              Prioridad de memoria de un programa: con poca RAM, Windows libera antes la de prioridad baja.
              Útil para programas en segundo plano (Steam, Discord). Dura hasta que el programa se cierra.

          mem-optimizer startup list
          mem-optimizer startup disable|enable <nombre> [--dry-run]
              Programas que se inician con Windows y su memoria actual. Igual que el Administrador de tareas.

          mem-optimizer sysmain on|off [--dry-run]
              Servicio SysMain (precarga de programas en RAM libre).

          mem-optimizer memtest [--dry-run]
              Programa el Diagnóstico de memoria de Windows; el resultado aparece luego en 'scan'.

          mem-optimizer monitor [--interval <segundos>] [--count <n>]
              Muestra el uso de memoria en tiempo real (Ctrl+C para salir).

          mem-optimizer log
              Muestra el registro de acciones realizadas.

          mem-optimizer version
              Muestra la versión.

        Todo se ejecuta como administrador: Windows pide permiso si hace falta.
        --dry-run simula la acción sin cambiar nada. Todas las acciones quedan registradas en:
        """;

    public static int Run(string[] args, bool elevatedCopy)
    {
        var list = args.ToList();
        bool dryRun = TakeFlag(list, "--dry-run");
        if (list.Count == 0 || list[0] is "help" or "-h" or "--help" or "/?")
        {
            Console.WriteLine(Usage + " " + AppPaths.LogFile);
            return list.Count == 0 ? ExitUsage : ExitOk;
        }
        if (list is ["version" or "--version"])
        {
            Console.WriteLine($"mem-optimizer {typeof(Cli).Assembly.GetName().Version!.ToString(3)}");
            return ExitOk;
        }
        // The elevated copy never asks again, so a policy that blocks elevation can't cause a loop.
        if (!elevatedCopy && !Elevation.IsElevated)
        {
            if (ElevatedConsole.Relaunch(args) is { } exitCode)
                return exitCode;
            Console.Error.WriteLine("MemOptimizer necesita permisos de administrador y no se concedieron.");
            return ExitFailed;
        }

        string command = list[0];
        list.RemoveAt(0);
        try
        {
            return command switch
            {
                "scan" => Scan(list),
                "free" when list.Count == 0 => Report(MemoryCleaner.FreeAll(dryRun)),
                "purge-standby" => Report(StandbyPurger.Purge(lowPriorityOnly: !TakeFlag(list, "--all"), dryRun)),
                "flush-modified" when list.Count == 0 => Report(MemoryCleaner.FlushModified(dryRun)),
                "flush-filecache" when list.Count == 0 => Report(MemoryCleaner.FlushFileCache(dryRun)),
                "trim" when list is ["--all"] => Report(WorkingSetTrimmer.TrimAll(dryRun)),
                "trim" when list.Count == 1 => Report(WorkingSetTrimmer.Trim(list[0], dryRun)),
                "pagefile" when list is ["auto"] => Report(PagefileManager.SetSystemManaged(dryRun)),
                "pagefile" when list is ["restore", var file] => Report(PagefileManager.Restore(file, dryRun)),
                "compression" when list is ["on"] => Report(CompressionManager.Set(enable: true, dryRun)),
                "compression" when list is ["off"] => Report(CompressionManager.Set(enable: false, dryRun)),
                "combine" when list.Count == 0 => Report(MemoryCombiner.Combine(dryRun)),
                "priority" when list is [var target, var level] => Priority(target, level, dryRun),
                "startup" when list is ["list"] => StartupList(),
                "startup" when list is ["disable", var name] => Report(StartupManager.SetEnabled(name, enable: false, dryRun)),
                "startup" when list is ["enable", var name] => Report(StartupManager.SetEnabled(name, enable: true, dryRun)),
                "sysmain" when list is ["on"] => Report(SysMainManager.Set(enable: true, dryRun)),
                "sysmain" when list is ["off"] => Report(SysMainManager.Set(enable: false, dryRun)),
                "memtest" when list.Count == 0 => Report(MemoryTest.Schedule(dryRun)),
                "monitor" => Monitor(list),
                "log" => ShowLog(),
                _ => UsageError($"Comando o argumentos no válidos: {string.Join(' ', args)}"),
            };
        }
        catch (FormatException e)
        {
            return UsageError(e.Message);
        }
    }

    private static int Scan(List<string> args)
    {
        bool json = TakeFlag(args, "--json");
        int leakSeconds = TakeInt(args, "--leaks") ?? 0;
        int interval = TakeInt(args, "--interval") ?? 5;
        if (args.Count > 0)
            return UsageError($"Argumento no reconocido: {args[0]}");
        if (leakSeconds < 0 || interval <= 0)
            return UsageError("--leaks y --interval deben ser positivos.");

        IReadOnlyList<LeakSuspect>? leaks = null;
        if (leakSeconds > 0)
        {
            if (!json)
                Console.Error.WriteLine($"Muestreando procesos durante {leakSeconds} s (cada {interval} s)...");
            var progress = new Progress<double>(p => { if (!json) Console.Error.Write($"\r  {p * 100:0}%   "); });
            var samples = ProcessProbe.SampleAsync(TimeSpan.FromSeconds(leakSeconds), TimeSpan.FromSeconds(interval), progress)
                .GetAwaiter().GetResult();
            if (!json)
                Console.Error.WriteLine();
            leaks = LeakDetector.Detect(samples);
        }

        var snapshot = SnapshotCollector.Collect();
        var findings = Analyzer.Analyze(snapshot, leaks);

        if (json)
            Console.WriteLine(ReportJson.Serialize(snapshot, findings, leaks));
        else
            PrintReport(snapshot, findings);
        return ExitOk;
    }

    private static void PrintReport(SystemSnapshot s, IReadOnlyList<Finding> findings)
    {
        var m = s.Memory;
        Console.WriteLine($"MemOptimizer — {s.OsVersion}");
        Console.WriteLine(
            $"RAM {Format(m.TotalBytes)} · en uso {Format(m.UsedBytes)} · disponible {Format(m.AvailableBytes)} " +
            $"({Percent(m.AvailableBytes / (double)m.TotalBytes)}) · comprometida {Format(m.CommittedBytes)}/{Format(m.CommitLimitBytes)}");

        foreach (var mod in s.Hardware.Modules)
        {
            Console.WriteLine(
                $"  {mod.DeviceLocator,-16} {Format(mod.CapacityBytes),7} {MemoryTypes.Name(mod.SmbiosMemoryType),-6} " +
                $"{Analyzer.ConfiguredMts(mod)} MT/s  {mod.Manufacturer} {mod.PartNumber}");
        }
        Console.WriteLine();

        foreach (var f in findings)
        {
            var (label, color) = f.Severity switch
            {
                Severity.Critical => ("CRÍTICO", ConsoleColor.Red),
                Severity.Warning => ("AVISO", ConsoleColor.Yellow),
                Severity.Info => ("INFO", ConsoleColor.Cyan),
                _ => ("OK", ConsoleColor.Green),
            };
            Console.ForegroundColor = color;
            Console.Write($"[{label}] ");
            Console.ResetColor();
            Console.WriteLine(f.Title);
            if (f.Severity == Severity.Ok)
                continue;
            foreach (var line in f.Detail.Split(Environment.NewLine))
                Console.WriteLine($"    {line}");
            if (f.Recommendation.Length > 0)
                Console.WriteLine($"    → {f.Recommendation}");
            if (f.Fix != FixAction.None)
                Console.WriteLine($"    Corrección automática: {Fixes.Command(f.Fix)}");
        }
    }

    private static int Priority(string target, string level, bool dryRun)
    {
        if (!MemoryPriorityManager.Names.TryGetValue(level, out var priority))
            return UsageError($"Prioridad '{level}' no válida. Usa: {string.Join(", ", MemoryPriorityManager.Names.Keys)}.");
        return Report(MemoryPriorityManager.Set(target, priority, dryRun));
    }

    private static int StartupList()
    {
        var entries = StartupProbe.Collect(ProcessProbe.Collect())
            .OrderByDescending(e => e.Enabled).ThenByDescending(e => e.RunningPrivateBytes).ToList();
        if (entries.Count == 0)
        {
            Console.WriteLine("No hay programas configurados para iniciarse con Windows.");
            return ExitOk;
        }
        foreach (var e in entries)
        {
            Console.ForegroundColor = e.Enabled ? ConsoleColor.Green : ConsoleColor.DarkGray;
            Console.Write(e.Enabled ? "[activado]    " : "[desactivado] ");
            Console.ResetColor();
            // A disabled entry's process may be running for other reasons (e.g. Edge opened by hand): don't attribute it.
            string memory = e.Enabled && e.RunningPrivateBytes > 0 ? Format(e.RunningPrivateBytes) : "-";
            string name = e.Name.Length > 28 ? e.Name[..27] + "…" : e.Name;
            Console.WriteLine($"{name,-28} {memory,8}  {StartupManager.Where(e)}");
            Console.ForegroundColor = ConsoleColor.DarkGray;
            Console.WriteLine($"              {e.Command}");
            Console.ResetColor();
        }
        Console.WriteLine();
        Console.WriteLine("Memoria = la que usa ahora el programa si está abierto. Cambiar: mem-optimizer startup disable|enable \"Nombre\"");
        return ExitOk;
    }

    private static int Monitor(List<string> args)
    {
        int interval = TakeInt(args, "--interval") ?? 2;
        int? count = TakeInt(args, "--count");
        if (args.Count > 0)
            return UsageError($"Argumento no reconocido: {args[0]}");
        if (interval <= 0 || count <= 0)
            return UsageError("--interval y --count deben ser positivos.");

        Console.WriteLine($"{"hora",-8}  {"en uso",8}  {"disponible",14}  {"standby",8}  {"libre",8}  {"modificada",10}  {"commit",6}");
        for (int i = 0; count is null || i < count; i++)
        {
            if (i > 0)
                Thread.Sleep(TimeSpan.FromSeconds(interval));
            var m = MemoryProbe.Collect();
            string available = $"{Format(m.AvailableBytes)} ({Percent(m.AvailableBytes / (double)m.TotalBytes)})";
            Console.WriteLine(
                $"{DateTime.Now:HH:mm:ss}  {Format(m.UsedBytes),8}  {available,14}  {Format(m.StandbyBytes),8}  " +
                $"{Format(m.FreeAndZeroBytes),8}  {Format(m.ModifiedBytes),10}  {Percent(m.CommittedBytes / (double)m.CommitLimitBytes),6}");
        }
        return ExitOk;
    }

    private static int Report(ActionResult result)
    {
        Console.ForegroundColor = result.Success ? ConsoleColor.Green : ConsoleColor.Red;
        Console.Write(result.Success ? "✔ " : "✘ ");
        Console.ResetColor();
        Console.WriteLine(result.Message);
        if (result.RebootRequired)
            Console.WriteLine("Reinicia Windows para que el cambio tenga efecto.");
        return result.Success ? ExitOk : ExitFailed;
    }

    private static int ShowLog()
    {
        if (!File.Exists(AppPaths.LogFile))
        {
            Console.WriteLine("Todavía no se ha realizado ninguna acción.");
            return ExitOk;
        }
        Console.Write(File.ReadAllText(AppPaths.LogFile));
        return ExitOk;
    }

    private static int UsageError(string message)
    {
        Console.Error.WriteLine(message);
        Console.Error.WriteLine("Ejecuta 'mem-optimizer help' para ver los comandos.");
        return ExitUsage;
    }

    private static bool TakeFlag(List<string> args, string flag) => args.RemoveAll(a => a == flag) > 0;

    private static int? TakeInt(List<string> args, string option)
    {
        int i = args.IndexOf(option);
        if (i < 0)
            return null;
        if (i + 1 >= args.Count || !int.TryParse(args[i + 1], NumberStyles.None, CultureInfo.InvariantCulture, out int value))
            throw new FormatException($"{option} necesita un número entero.");
        args.RemoveRange(i, 2);
        return value;
    }
}
