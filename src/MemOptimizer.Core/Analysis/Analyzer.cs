using MemOptimizer.Core.Probes;
using static MemOptimizer.Core.ByteSize;

namespace MemOptimizer.Core.Analysis;

/// <summary>Pure rules: snapshot in, findings out. No I/O, so every rule is unit-testable.</summary>
public static class Analyzer
{
    public const double AvailableCritical = 0.10;
    public const double AvailableWarning = 0.20;
    public const double CommitCritical = 0.90;
    public const double CommitWarning = 0.80;
    public const double CommitPeakWarning = 0.85;
    public const double ReservedFraction = 0.08;
    public const double NonPagedFraction = 0.10;
    public const double SingleProcessWarning = 0.50;
    public const int TopProcessGroups = 5;
    public const int RefreshRateMargin = 10; // ignores 59/60 and 143/144 pairs

    public static IReadOnlyList<Finding> Analyze(SystemSnapshot s, IReadOnlyList<LeakSuspect>? leaks = null)
    {
        var findings = new List<Finding>();
        CheckSpeed(s.Hardware, findings);
        CheckChannels(s.Hardware, findings);
        CheckMixedModules(s.Hardware, findings);
        CheckHardwareReserved(s.Hardware, findings);
        CheckAvailable(s.Memory, findings);
        CheckCommit(s, findings);
        CheckPagefile(s, findings);
        CheckCompression(s.Compression, findings);
        CheckNonPagedPool(s.Memory, findings);
        CheckUpgrade(s, findings);
        CheckTopProcesses(s, findings);
        CheckMemoryTest(s.LastMemoryTest, findings);
        CheckSysMain(s.SysMain, findings);
        CheckStartup(s.Startup, findings);
        CheckGaming(s.Gaming, s.Hardware.IsLaptop, findings);
        foreach (var leak in leaks ?? [])
            findings.Add(LeakFinding(leak));

        // OrderBy is stable: rule order is kept within a severity.
        return findings.OrderByDescending(f => f.Severity).ToList();
    }

    private static string Label(MemoryModule m) =>
        !string.IsNullOrEmpty(m.DeviceLocator) ? m.DeviceLocator : m.BankLabel;

    /// <summary>Some firmware reports the clock in MHz (half the MT/s data rate).</summary>
    public static uint ConfiguredMts(MemoryModule m) =>
        m.ConfiguredSpeedMts != 0 && m.ConfiguredSpeedMts * 2 == m.RatedSpeedMts ? m.RatedSpeedMts : m.ConfiguredSpeedMts;

    private static void CheckSpeed(HardwareInfo hw, List<Finding> findings)
    {
        if (hw.Modules.Count == 0)
        {
            findings.Add(new Finding("ram.unknown", Severity.Info,
                "No se pudo leer la información de los módulos de RAM",
                "El firmware no expone datos SMBIOS de la memoria (habitual en máquinas virtuales).",
                "Sin acción: los demás diagnósticos siguen siendo válidos."));
            return;
        }

        var slow = new List<string>();
        uint configuredMax = 0;
        foreach (var m in hw.Modules)
        {
            uint configured = ConfiguredMts(m);
            configuredMax = Math.Max(configuredMax, configured);
            uint decoded = PartNumberDecoder.TryGetRatedSpeed(m.PartNumber) ?? 0;
            uint rated = Math.Max(m.RatedSpeedMts, decoded);
            if (configured == 0 || rated <= configured)
                continue;
            string source = decoded > m.RatedSpeedMts ? $" según su número de pieza ({m.PartNumber})" : "";
            slow.Add($"{Label(m)}: funciona a {configured} MT/s, admite {rated} MT/s{source}.");
        }

        if (slow.Count == 0)
        {
            findings.Add(new Finding("ram.speed", Severity.Ok,
                $"La RAM funciona a su velocidad nominal ({configuredMax} MT/s)",
                "La velocidad configurada coincide con la que anuncian los módulos.", ""));
            return;
        }

        findings.Add(hw.IsLaptop
            ? new Finding("ram.speed", Severity.Info,
                "La RAM funciona por debajo de la velocidad que admite",
                string.Join(Environment.NewLine, slow),
                "En portátiles la velocidad la fija el procesador o el fabricante y normalmente no se puede cambiar. " +
                "Si vas a ampliar, no pagues de más por módulos más rápidos de lo que admite el equipo.")
            : new Finding("ram.speed", Severity.Warning,
                "La RAM funciona por debajo de la velocidad que admite",
                string.Join(Environment.NewLine, slow) + Environment.NewLine +
                "Los kits de alto rendimiento arrancan a la velocidad JEDEC base hasta que se activa su perfil.",
                "Entra en la BIOS/UEFI y activa el perfil XMP (Intel) o EXPO/DOCP (AMD). Es un ajuste soportado por el " +
                "fabricante de la RAM; comprueba antes la velocidad máxima que admiten tu placa y tu procesador. " +
                "Si el equipo se vuelve inestable, vuelve al perfil por defecto o baja un escalón de velocidad. " +
                "Después, comprueba la estabilidad con 'Probar la RAM' (pestaña Herramientas, o 'mem-optimizer memtest')."));
    }

    private static void CheckChannels(HardwareInfo hw, List<Finding> findings)
    {
        if (hw.Modules.Count == 0)
            return;

        var channels = hw.Modules.Select(ChannelParser.TryGetChannel).ToList();
        bool allParsed = channels.All(c => c is not null);
        var distinct = channels.OfType<char>().Distinct().OrderBy(c => c).ToList();

        if (allParsed && distinct.Count >= 2)
        {
            findings.Add(new Finding("ram.channels", Severity.Ok,
                $"Memoria en doble canal o superior (canales {string.Join(", ", distinct)})",
                "Los módulos están repartidos entre canales, así que se aprovecha todo el ancho de banda.", ""));
            return;
        }

        bool singleModule = hw.Modules.Count == 1;
        if (!allParsed && !singleModule)
        {
            findings.Add(new Finding("ram.channels", Severity.Info,
                "No se pudo determinar el modo de canal",
                $"Hay {hw.Modules.Count} módulos, pero el firmware no indica en qué canal está cada uno.",
                "Asegúrate de que ocupan las ranuras recomendadas en el manual de la placa (suelen ser A2 y B2)."));
            return;
        }

        if (singleModule && hw.TotalSlots == 1)
            return; // nothing the user can do on a single-slot board

        findings.Add(new Finding("ram.channels", Severity.Warning,
            "La memoria funciona en canal simple",
            singleModule
                ? "Solo hay un módulo instalado: el procesador usa la mitad del ancho de banda disponible. " +
                  "Afecta sobre todo a juegos y a gráficas integradas."
                : $"Los {hw.Modules.Count} módulos están en el mismo canal ({distinct[0]}).",
            singleModule
                ? "Añade un segundo módulo idéntico (misma capacidad y velocidad) en la ranura del otro canal; " +
                  "consulta el manual de la placa (normalmente A2 y B2)."
                : "Mueve los módulos para que queden en canales distintos (normalmente A2 y B2, según el manual)."));
    }

    private static void CheckMixedModules(HardwareInfo hw, List<Finding> findings)
    {
        if (hw.Modules.Count < 2)
            return;
        var kinds = hw.Modules
            .Select(m => (m.CapacityBytes, Part: m.PartNumber.Trim().ToUpperInvariant()))
            .Distinct()
            .ToList();
        if (kinds.Count < 2)
            return;

        findings.Add(new Finding("ram.mixed", Severity.Info,
            "Hay módulos de RAM distintos",
            string.Join(Environment.NewLine, hw.Modules.Select(m => $"{Label(m)}: {Format(m.CapacityBytes)} {m.Manufacturer} {m.PartNumber}".TrimEnd())),
            "Funcionan, pero todos irán a la velocidad del más lento y, con capacidades distintas, parte de la memoria " +
            "puede quedar en canal simple (modo flex). Para el máximo rendimiento usa un kit idéntico."));
    }

    private static void CheckHardwareReserved(HardwareInfo hw, List<Finding> findings)
    {
        ulong installed = hw.InstalledBytes;
        if (installed == 0 || hw.VisibleBytes == 0 || hw.VisibleBytes >= installed)
            return;
        ulong reserved = installed - hw.VisibleBytes;
        if (reserved <= Math.Max(GiB, (ulong)(installed * ReservedFraction)))
            return;

        findings.Add(new Finding("ram.reserved", Severity.Info,
            $"{Format(reserved)} de RAM reservados por hardware",
            $"Instalada: {Format(installed)}. Visible para Windows: {Format(hw.VisibleBytes)}.",
            "Normalmente es memoria asignada a la gráfica integrada. Si usas una gráfica dedicada, pon en 'Auto' o " +
            "reduce el tamaño de memoria de la iGPU (UMA frame buffer) en la BIOS."));
    }

    private static void CheckAvailable(MemoryStatus m, List<Finding> findings)
    {
        if (m.TotalBytes == 0)
            return;
        double ratio = m.AvailableBytes / (double)m.TotalBytes;
        string title = $"Memoria disponible: {Format(m.AvailableBytes)} de {Format(m.TotalBytes)} ({Percent(ratio)})";
        string detail =
            $"En caché standby: {Format(m.StandbyBytes)}. Libre: {Format(m.FreeAndZeroBytes)}. " +
            "La memoria 'disponible' incluye la caché standby, que Windows reutiliza al instante; por eso no hace falta 'limpiar' la RAM.";

        var severity = ratio < AvailableCritical ? Severity.Critical
            : ratio < AvailableWarning ? Severity.Warning
            : Severity.Ok;
        findings.Add(new Finding("mem.available", severity, title, detail,
            severity == Severity.Ok ? ""
                : "Cierra los programas que no uses (mira la lista de procesos). Si te pasa a menudo, ampliar la RAM es la solución real."));
    }

    private static void CheckCommit(SystemSnapshot s, List<Finding> findings)
    {
        var m = s.Memory;
        if (m.CommitLimitBytes == 0)
            return;
        double ratio = m.CommittedBytes / (double)m.CommitLimitBytes;
        var severity = ratio >= CommitCritical ? Severity.Critical
            : ratio >= CommitWarning ? Severity.Warning
            : Severity.Ok;
        bool canAutoManage = !s.Pagefile.AutomaticManaged;

        findings.Add(new Finding("mem.commit", severity,
            $"Memoria comprometida: {Format(m.CommittedBytes)} de {Format(m.CommitLimitBytes)} ({Percent(ratio)})",
            "Es la memoria que los programas han reservado (RAM + archivo de paginación). Al llegar al límite, " +
            "los programas fallan con errores de 'memoria insuficiente'.",
            severity == Severity.Ok ? ""
                : "Cierra programas o amplía el límite dejando el archivo de paginación administrado por Windows.",
            severity != Severity.Ok && canAutoManage ? FixAction.PagefileSystemManaged : FixAction.None));
    }

    private static void CheckPagefile(SystemSnapshot s, List<Finding> findings)
    {
        var p = s.Pagefile;
        var m = s.Memory;
        if (p.AutomaticManaged)
        {
            findings.Add(new Finding("pagefile", Severity.Ok,
                "Archivo de paginación administrado por Windows", "Es la configuración recomendada.", ""));
            return;
        }

        if (p.Settings.Count == 0)
        {
            findings.Add(new Finding("pagefile", Severity.Warning,
                "El archivo de paginación está desactivado",
                $"Sin él, el límite de memoria comprometida es solo la RAM física ({Format(m.TotalBytes)}): los programas pueden " +
                "fallar aunque haya RAM en caché, y Windows no puede guardar volcados tras un pantallazo azul. " +
                "Desactivarlo no acelera el sistema.",
                "Actívalo en modo 'administrado por el sistema' (requiere reiniciar).",
                FixAction.PagefileSystemManaged));
            return;
        }

        string config = string.Join("; ", p.Settings.Select(x => x.SystemManagedSize
            ? $"{x.Path} (tamaño automático)"
            : $"{x.Path} {x.InitialMb}-{x.MaximumMb} MB"));
        double peak = m.CommitLimitBytes == 0 ? 0 : m.CommitPeakBytes / (double)m.CommitLimitBytes;
        if (peak >= CommitPeakWarning)
        {
            findings.Add(new Finding("pagefile", Severity.Warning,
                "El archivo de paginación manual se queda corto",
                $"Configuración: {config}. El pico de memoria comprometida desde el arranque llegó a " +
                $"{Format(m.CommitPeakBytes)} de {Format(m.CommitLimitBytes)} ({Percent(peak)}).",
                "Déjalo administrado por Windows para que crezca cuando haga falta (requiere reiniciar).",
                FixAction.PagefileSystemManaged));
            return;
        }

        findings.Add(new Finding("pagefile", Severity.Ok,
            "Archivo de paginación configurado manualmente con margen suficiente",
            $"Configuración: {config}. Pico de memoria comprometida: {Percent(peak)} del límite.", ""));
    }

    private static void CheckCompression(CompressionState state, List<Finding> findings)
    {
        if (state == CompressionState.Enabled)
        {
            findings.Add(new Finding("compression", Severity.Ok,
                "Compresión de memoria activada",
                "Windows comprime páginas poco usadas en lugar de escribirlas al disco.", ""));
        }
        else if (state == CompressionState.Disabled)
        {
            findings.Add(new Finding("compression", Severity.Info,
                "Compresión de memoria desactivada",
                "Cuando falta RAM, Windows escribe las páginas al disco en lugar de comprimirlas en memoria, " +
                "lo que es bastante más lento.",
                "Actívala (es la opción por defecto de Windows; requiere reiniciar).",
                FixAction.EnableCompression));
        }
    }

    private static void CheckNonPagedPool(MemoryStatus m, List<Finding> findings)
    {
        if (m.TotalBytes == 0)
            return;
        ulong threshold = Math.Max(GiB, (ulong)(m.TotalBytes * NonPagedFraction));
        if (m.NonPagedPoolBytes <= threshold)
            return;
        findings.Add(new Finding("pool.nonpaged", Severity.Warning,
            $"Pool no paginado alto: {Format(m.NonPagedPoolBytes)}",
            "Es memoria del kernel que no puede ir al disco. Un valor tan alto suele indicar una fuga en un driver.",
            "Actualiza los drivers de red, Wi-Fi, VPN, antivirus y software de iluminación RGB. Para identificar " +
            "el driver exacto usa 'poolmon' (Windows Driver Kit) o RAMMap de Sysinternals."));
    }

    private static void CheckUpgrade(SystemSnapshot s, List<Finding> findings)
    {
        var hw = s.Hardware;
        var m = s.Memory;
        if (m.TotalBytes == 0)
            return;
        bool overCommitted = m.CommittedBytes > m.TotalBytes;
        bool lowAvailable = m.AvailableBytes / (double)m.TotalBytes < AvailableWarning;
        if (!overCommitted && !lowAvailable)
            return;

        int freeSlots = hw.TotalSlots > hw.Modules.Count ? hw.TotalSlots - hw.Modules.Count : 0;
        ulong installed = hw.InstalledBytes;
        ulong headroom = hw.MaxCapacityBytes > installed ? hw.MaxCapacityBytes - installed : 0;
        if (freeSlots == 0 && headroom == 0)
            return;

        var parts = new List<string>();
        if (overCommitted)
            parts.Add($"La memoria comprometida ({Format(m.CommittedBytes)}) supera la RAM física ({Format(m.TotalBytes)}), así que Windows está usando el disco.");
        if (hw.TotalSlots > 0)
            parts.Add($"Ranuras libres: {freeSlots} de {hw.TotalSlots}.");
        if (hw.MaxCapacityBytes > 0)
            parts.Add($"Capacidad máxima según la BIOS: {Format(hw.MaxCapacityBytes)}.");

        findings.Add(new Finding("ram.upgrade", Severity.Info,
            "Ampliar la RAM mejoraría el rendimiento",
            string.Join(" ", parts),
            freeSlots > 0
                ? "Añade módulos idénticos a los actuales (mismo modelo) para conservar el doble canal y la velocidad."
                : "Sustituye los módulos por un kit de mayor capacidad."));
    }

    private static void CheckTopProcesses(SystemSnapshot s, List<Finding> findings)
    {
        var groups = s.Processes
            .Where(p => p.Name != ProcessProbe.MemoryCompressionProcess)
            .GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g => (Name: g.First().Name, Count: g.Count(), Private: g.Aggregate(0UL, (sum, p) => sum + p.PrivateBytes)))
            .OrderByDescending(g => g.Private)
            .Take(TopProcessGroups)
            .ToList();
        if (groups.Count == 0)
            return;

        string detail = string.Join(Environment.NewLine, groups.Select(g =>
            $"{g.Name}{(g.Count > 1 ? $" (×{g.Count})" : "")}: {Format(g.Private)}"));
        var top = groups[0];
        bool dominant = s.Memory.TotalBytes > 0 && top.Private > s.Memory.TotalBytes * SingleProcessWarning;

        findings.Add(new Finding("proc.top",
            dominant ? Severity.Warning : Severity.Info,
            dominant
                ? $"{top.Name} usa más de la mitad de la RAM ({Format(top.Private)})"
                : "Programas que más memoria usan",
            detail,
            dominant
                ? "Si no lo esperabas, reinicia ese programa. Con 'Buscar fugas' puedes comprobar si su memoria crece sin parar."
                : ""));
    }

    private static void CheckMemoryTest(MemoryTestResult? test, List<Finding> findings)
    {
        if (test is null)
            return;
        string when = test.When.LocalDateTime.ToString("g");
        findings.Add(test.ErrorsFound
            ? new Finding("ram.memtest", Severity.Critical,
                "El test de memoria de Windows encontró errores de hardware",
                $"Último Diagnóstico de memoria de Windows: {when}. Los errores de RAM causan cuelgues, pantallazos azules y archivos corruptos.",
                "Si activaste XMP/EXPO o subiste la velocidad, vuelve al perfil por defecto y repite el test. Si persiste, " +
                "prueba los módulos de uno en uno para localizar el defectuoso y cámbialo (suele estar en garantía).")
            : new Finding("ram.memtest", Severity.Ok,
                $"Último test de memoria sin errores ({when})",
                "El Diagnóstico de memoria de Windows no encontró errores.", ""));
    }

    private static void CheckSysMain(ServiceState state, List<Finding> findings)
    {
        if (state == ServiceState.Running)
        {
            findings.Add(new Finding("sysmain", Severity.Ok,
                "SysMain activo", "Windows precarga en la RAM libre los programas que usas a menudo.", ""));
        }
        else if (state is ServiceState.Stopped or ServiceState.Disabled)
        {
            findings.Add(new Finding("sysmain", Severity.Info,
                $"El servicio SysMain está {(state == ServiceState.Disabled ? "deshabilitado" : "detenido")}",
                "SysMain (antes Superfetch) usa la RAM que está libre para precargar los programas que más usas, y la cede al " +
                "instante cuando hace falta. Muchas guías de 'optimización' lo desactivan, lo que suele alargar los tiempos de carga, " +
                "sobre todo con disco duro mecánico.",
                "Actívalo. Si lo desactivaste por un problema concreto (uso de disco al 100 % en un HDD), puedes dejarlo así.",
                FixAction.EnableSysMain));
        }
    }

    private static void CheckStartup(IReadOnlyList<StartupEntry> startup, List<Finding> findings)
    {
        var enabled = startup.Where(e => e.Enabled).OrderByDescending(e => e.RunningPrivateBytes).ToList();
        if (enabled.Count == 0)
        {
            findings.Add(new Finding("startup", Severity.Ok, "Ningún programa se inicia con Windows", "", ""));
            return;
        }

        ulong total = enabled.Aggregate(0UL, (sum, e) => sum + e.RunningPrivateBytes);
        findings.Add(new Finding("startup", Severity.Info,
            $"{enabled.Count} programa(s) se inician con Windows" + (total > 0 ? $" (usan {Format(total)} ahora)" : ""),
            string.Join(Environment.NewLine, enabled.Select(e =>
                $"{e.Name}: {(e.RunningPrivateBytes > 0 ? Format(e.RunningPrivateBytes) : "no está en ejecución")}")),
            "Desactiva los que no necesites nada más arrancar: mem-optimizer startup disable \"Nombre\" (o en la pestaña Inicio). " +
            "No se borra nada; es lo mismo que hace el Administrador de tareas y se revierte con 'startup enable'."));
    }

    /// <summary>Settings that cost performance in games. Advice only: nothing here is changed automatically.</summary>
    private static void CheckGaming(GamingInfo g, bool laptop, List<Finding> findings)
    {
        int before = findings.Count;
        // On a laptop these are often chosen on purpose, to save battery.
        var severity = laptop ? Severity.Info : Severity.Warning;

        foreach (var d in g.Displays.Where(d => d.MaxHz >= d.CurrentHz + RefreshRateMargin))
        {
            findings.Add(new Finding($"game.refresh.{d.Name}", severity,
                $"Juegos: {d.Name} funciona a {d.CurrentHz} Hz y admite {d.MaxHz} Hz",
                $"Con la resolución actual ({d.Width} × {d.Height}) puede mostrar más imágenes por segundo de las que muestra ahora.",
                $"Configuración > Sistema > Pantalla > Pantalla avanzada > Elegir una frecuencia de actualización: {d.MaxHz} Hz. " +
                "Windows vuelve atrás solo si no confirmas el cambio."));
        }

        if (g.PowerSaver)
        {
            findings.Add(new Finding("game.power", severity,
                "Juegos: el plan de energía es 'Economizador'",
                "Este plan reduce la velocidad del procesador para ahorrar energía.",
                "Panel de control > Opciones de energía: elige 'Equilibrado' o 'Alto rendimiento'."));
        }
        if (g.CpuMaxPercent is < 100 and var max)
        {
            findings.Add(new Finding("game.cpulimit", severity,
                $"Juegos: el plan de energía limita el procesador al {max} %",
                "Con ese límite el procesador no llega a su velocidad máxima, ni siquiera cuando un juego la necesita. " +
                "A veces se pone a propósito para bajar la temperatura o el ruido.",
                "Opciones de energía > Cambiar la configuración avanzada > Administración de energía del procesador > " +
                "Estado máximo del procesador: 100 %."));
        }
        if (g.BackgroundRecording)
        {
            findings.Add(new Finding("game.recording", Severity.Info,
                "Juegos: Windows graba la pantalla en segundo plano mientras juegas",
                "Sirve para guardar lo que acaba de pasar, pero usa memoria, disco y tarjeta gráfica todo el tiempo.",
                "Si no lo usas: Configuración > Juegos > Capturas > desactiva la grabación en segundo plano."));
        }
        if (!g.GameMode)
        {
            findings.Add(new Finding("game.mode", Severity.Info,
                "Juegos: el Modo de juego de Windows está desactivado",
                "Da prioridad al juego y pospone las instalaciones de Windows Update mientras juegas.",
                "Configuración > Juegos > Modo de juego > Activado."));
        }

        if (findings.Count == before)
        {
            findings.Add(new Finding("game", Severity.Ok, "Juegos: configuración de Windows correcta",
                "Se revisó la frecuencia de los monitores, el plan de energía, la grabación en segundo plano y el Modo de juego.", ""));
        }
    }

    private static Finding LeakFinding(LeakSuspect leak) => new(
        $"proc.leak.{leak.Pid}", Severity.Warning,
        $"Posible fuga de memoria: {leak.Name} (PID {leak.Pid})",
        $"Su memoria privada creció de {Format(leak.StartPrivateBytes)} a {Format(leak.EndPrivateBytes)} en " +
        $"{leak.Duration.TotalSeconds:0} s (≈ {leak.GrowthMbPerMinute:0} MB/min) de forma sostenida.",
        "Reinicia ese programa para recuperar la memoria y actualízalo. Si se repite, avisa a su desarrollador.");
}
