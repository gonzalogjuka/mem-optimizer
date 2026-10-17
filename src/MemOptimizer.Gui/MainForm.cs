using System.ComponentModel;
using System.Diagnostics;
using MemOptimizer.Core;
using MemOptimizer.Core.Actions;
using MemOptimizer.Core.Analysis;
using MemOptimizer.Core.Native;
using MemOptimizer.Core.Probes;
using static MemOptimizer.Core.ByteSize;

namespace MemOptimizer.Gui;

internal sealed class MainForm : Form
{
    private const int LeakScanSeconds = 60;
    private const int LeakScanIntervalSeconds = 5;
    private const int ErrorCancelled = 1223; // user declined the UAC prompt

    private readonly bool _elevated = Elevation.IsElevated;

    private readonly Label _summary = new() { Dock = DockStyle.Top, AutoSize = false, Height = 48, Padding = new Padding(8, 6, 8, 0) };
    private readonly Button _scan = new() { Text = "Analizar", AutoSize = true };
    private readonly Button _leaks = new() { Text = $"Buscar fugas ({LeakScanSeconds} s)", AutoSize = true };
    private readonly Button _export = new() { Text = "Exportar informe…", AutoSize = true, Enabled = false };
    private readonly Button _elevate = new() { Text = "Reiniciar como administrador", AutoSize = true };

    private readonly ListView _findings = NewList(("Estado", 80), ("Hallazgo", 420));
    private readonly RichTextBox _detail = new() { Dock = DockStyle.Fill, ReadOnly = true, BorderStyle = BorderStyle.None, BackColor = SystemColors.Window, DetectUrls = false };
    private readonly Button _fix = new() { Text = "Aplicar corrección", Dock = DockStyle.Bottom, Height = 36, Enabled = false };
    private Font? _boldFont;

    private readonly ListView _modules = NewList(("Ranura", 140), ("Capacidad", 80), ("Tipo", 60), ("Funciona a", 90), ("Anunciada", 90), ("Fabricante", 110), ("Número de pieza", 200));
    private readonly ListView _processes = NewList(("Programa", 220), ("PID", 70), ("Memoria privada", 120), ("En RAM", 110));
    private readonly Button _trim = new() { Text = "Recortar seleccionado", AutoSize = true, Enabled = false };
    private readonly Button _priorityLow = new() { Text = "Prioridad de memoria baja", AutoSize = true, Enabled = false };
    private readonly Button _priorityNormal = new() { Text = "Prioridad normal", AutoSize = true, Enabled = false };

    private readonly ListView _startup = NewList(("Programa", 220), ("Estado", 90), ("Dónde", 170), ("Memoria ahora", 100), ("Comando", 420));
    private readonly Button _startupDisable = new() { Text = "Desactivar al inicio", AutoSize = true, Enabled = false };
    private readonly Button _startupEnable = new() { Text = "Activar al inicio", AutoSize = true, Enabled = false };

    private readonly System.Windows.Forms.Timer _liveTimer = new() { Interval = 3000 };
    private string _summaryStatus = "";
    private bool _busy;
    private bool _refreshing;

    private readonly ToolStripStatusLabel _status = new() { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly ToolStripProgressBar _progress = new() { Visible = false, Width = 160 };

    private SystemSnapshot? _snapshot;
    private IReadOnlyList<Finding> _currentFindings = [];
    private IReadOnlyList<LeakSuspect>? _currentLeaks;

    public MainForm()
    {
        Text = $"MemOptimizer{(_elevated ? " (administrador)" : "")}";
        Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!);
        MinimumSize = new Size(860, 560);
        Size = new Size(1040, 680);
        StartPosition = FormStartPosition.CenterScreen;

        var tabs = new TabControl { Dock = DockStyle.Fill };
        tabs.TabPages.Add(BuildDiagnosticsTab());
        tabs.TabPages.Add(new TabPage("Módulos de RAM") { Controls = { _modules } });
        tabs.TabPages.Add(BuildProcessesTab());
        tabs.TabPages.Add(BuildStartupTab());
        tabs.TabPages.Add(BuildToolsTab());

        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(6) };
        toolbar.Controls.AddRange([_scan, _leaks, _export]);
        if (!_elevated)
            toolbar.Controls.Add(_elevate);

        var statusStrip = new StatusStrip();
        statusStrip.Items.AddRange([_status, _progress]);

        Controls.Add(tabs);
        Controls.Add(_summary);
        Controls.Add(toolbar);
        Controls.Add(statusStrip);

        _scan.Click += async (_, _) => await ScanAsync(leakSeconds: 0);
        _leaks.Click += async (_, _) => await ScanAsync(LeakScanSeconds);
        _export.Click += (_, _) => Export();
        _elevate.Click += (_, _) => RelaunchElevated();
        _findings.SelectedIndexChanged += (_, _) => ShowSelectedFinding();
        _fix.Click += async (_, _) => await ApplyFixAsync();
        _processes.SelectedIndexChanged += (_, _) =>
            _trim.Enabled = _priorityLow.Enabled = _priorityNormal.Enabled = _processes.SelectedItems.Count == 1;
        _trim.Click += async (_, _) => await TrimSelectedAsync();
        _priorityLow.Click += async (_, _) => await SetPrioritySelectedAsync(MemoryPriority.Low);
        _priorityNormal.Click += async (_, _) => await SetPrioritySelectedAsync(MemoryPriority.Normal);
        _startup.SelectedIndexChanged += (_, _) => UpdateStartupButtons();
        _startupDisable.Click += async (_, _) => await SetStartupSelectedAsync(enable: false);
        _startupEnable.Click += async (_, _) => await SetStartupSelectedAsync(enable: true);
        _liveTimer.Tick += async (_, _) => await RefreshLiveAsync();
        FormClosed += (_, _) => _liveTimer.Dispose();
        _liveTimer.Start();

        Shown += async (_, _) => await ScanAsync(leakSeconds: 0);
    }

    private TabPage BuildDiagnosticsTab()
    {
        var split = new SplitContainer { Dock = DockStyle.Fill };
        // SplitterDistance throws if set before the control has its real width.
        Load += (_, _) => split.SplitterDistance = split.Width * 55 / 100;
        split.Panel1.Controls.Add(_findings);
        var right = new Panel { Dock = DockStyle.Fill, Padding = new Padding(8) };
        right.Controls.Add(_detail);
        right.Controls.Add(_fix);
        split.Panel2.Controls.Add(right);
        return new TabPage("Diagnóstico") { Controls = { split } };
    }

    private TabPage BuildProcessesTab()
    {
        var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(6) };
        bar.Controls.AddRange([_trim, _priorityLow, _priorityNormal]);
        bar.Controls.Add(new Label
        {
            AutoSize = true,
            MaximumSize = new Size(900, 0),
            Padding = new Padding(6, 4, 0, 0),
            Text = "Recortar: mueve la memoria de un programa inactivo a la caché; si la vuelve a usar, se recarga.\r\n" +
                   "Prioridad baja: si falta RAM, Windows libera antes la memoria de ese programa que la del que estás usando " +
                   "(ideal para Steam, Discord o el navegador mientras juegas). Dura hasta que se cierra.",
        });
        return new TabPage("Procesos") { Controls = { _processes, bar } };
    }

    private TabPage BuildStartupTab()
    {
        var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(6) };
        bar.Controls.AddRange([_startupDisable, _startupEnable]);
        bar.Controls.Add(new Label
        {
            AutoSize = true,
            MaximumSize = new Size(700, 0),
            Padding = new Padding(6, 4, 0, 0),
            Text = "Igual que el Administrador de tareas: no se borra nada y se puede volver a activar. " +
                   "Se aplica en el próximo inicio de sesión.",
        });
        return new TabPage("Inicio") { Controls = { _startup, bar } };
    }

    private TabPage BuildToolsTab()
    {
        var actions = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.TopDown, Padding = new Padding(8), WrapContents = false };

        void Add(string text, string help, string confirmation, bool needsAdmin, Func<ActionResult> action, bool primary = false)
        {
            var button = new Button { Text = text, AutoSize = true };
            if (primary)
            {
                button.Font = new Font(button.Font.FontFamily, 11f, FontStyle.Bold);
                button.Padding = new Padding(10, 4, 10, 4);
            }
            button.Click += async (_, _) => await RunActionAsync(confirmation, needsAdmin, action);
            actions.Controls.Add(button);
            actions.Controls.Add(new Label { Text = help, AutoSize = true, MaximumSize = new Size(900, 0), Padding = new Padding(0, 0, 0, 10) });
        }

        Add("Liberar RAM ahora (todo)",
            "Hace todo lo de abajo seguido: combina páginas, recorta todos los programas, vacía la caché de archivos, " +
            "escribe la memoria modificada a disco y vacía la caché standby. Deja la máxima RAM libre (útil antes de abrir un juego " +
            "o programa pesado). Durante un rato los programas recargarán del disco lo que vuelvan a usar.",
            "¿Liberar toda la RAM posible ahora? Los programas abiertos pueden ir algo más lentos unos segundos mientras recargan.",
            needsAdmin: true, () => MemoryCleaner.FreeAll(dryRun: false), primary: true);
        Add("Combinar páginas de memoria idénticas",
            "Fusiona páginas de RAM con el mismo contenido (Windows lo hace solo de vez en cuando). No saca nada de memoria, así que no hay recargas después.",
            "¿Combinar ahora las páginas de memoria idénticas? Tarda unos segundos.",
            needsAdmin: true, () => MemoryCombiner.Combine(dryRun: false));
        Add("Recortar todos los programas",
            "Saca de la RAM la memoria que los programas no están usando ahora mismo (como 'Recortar' en Procesos, pero con todos). " +
            "Los procesos críticos de Windows no se tocan. Sin administrador solo recorta tus propios programas.",
            "¿Recortar la memoria de todos los programas? Lo que vuelvan a usar se recarga solo.",
            needsAdmin: false, () => WorkingSetTrimmer.TrimAll(dryRun: false));
        Add("Vaciar caché de archivos del sistema",
            "Saca de la RAM los archivos que Windows tiene abiertos en caché. Pasan a la caché standby.",
            "¿Vaciar la caché de archivos del sistema?",
            needsAdmin: true, () => MemoryCleaner.FlushFileCache(dryRun: false));
        Add("Escribir memoria modificada a disco",
            "Guarda en disco las páginas pendientes de escribir para que se puedan liberar al instante cuando haga falta RAM.",
            "¿Escribir ahora la memoria modificada a disco?",
            needsAdmin: true, () => MemoryCleaner.FlushModified(dryRun: false));
        Add("Vaciar caché standby (baja prioridad)",
            "Libera la caché de archivos poco usada. Útil si un juego da tirones cuando la memoria libre está casi a cero.",
            "¿Vaciar la parte de baja prioridad de la caché standby?",
            needsAdmin: true, () => StandbyPurger.Purge(lowPriorityOnly: true, dryRun: false));
        Add("Vaciar toda la caché standby",
            "Igual que la anterior pero con toda la caché. Los programas abrirán archivos algo más lento hasta que se vuelva a llenar.",
            "¿Vaciar toda la caché standby?",
            needsAdmin: true, () => StandbyPurger.Purge(lowPriorityOnly: false, dryRun: false));

        return new TabPage("Herramientas") { Controls = { actions }, AutoScroll = true };
    }

    private static ListView NewList(params (string Title, int Width)[] columns)
    {
        var list = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, MultiSelect = false, HideSelection = false };
        foreach (var (title, width) in columns)
            list.Columns.Add(title, width);
        return list;
    }

    private async Task ScanAsync(int leakSeconds)
    {
        SetBusy(true, leakSeconds > 0 ? $"Midiendo la memoria de cada proceso durante {leakSeconds} s…" : "Analizando…");
        try
        {
            IReadOnlyList<LeakSuspect>? leaks = null;
            if (leakSeconds > 0)
            {
                _progress.Style = ProgressBarStyle.Continuous;
                var progress = new Progress<double>(p => _progress.Value = (int)(p * 100));
                var samples = await ProcessProbe.SampleAsync(
                    TimeSpan.FromSeconds(leakSeconds), TimeSpan.FromSeconds(LeakScanIntervalSeconds), progress);
                leaks = LeakDetector.Detect(samples);
            }

            var snapshot = await Task.Run(SnapshotCollector.Collect);
            Render(snapshot, Analyzer.Analyze(snapshot, leaks), leaks);
            _status.Text = leaks is null
                ? $"Análisis completado a las {snapshot.Timestamp:HH:mm:ss}."
                : $"Búsqueda de fugas completada: {leaks.Count} sospechoso(s).";
        }
        catch (Exception e) // UI boundary: report instead of crashing the app
        {
            _status.Text = "Error durante el análisis.";
            MessageBox.Show(this, e.Message, "Error al analizar", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            SetBusy(false, null);
        }
    }

    private void Render(SystemSnapshot s, IReadOnlyList<Finding> findings, IReadOnlyList<LeakSuspect>? leaks)
    {
        _snapshot = s;
        _currentFindings = findings;
        _currentLeaks = leaks;
        _export.Enabled = true;

        int critical = findings.Count(f => f.Severity == Severity.Critical);
        int warnings = findings.Count(f => f.Severity == Severity.Warning);
        _summaryStatus = critical + warnings == 0
            ? "Sin problemas importantes."
            : $"{critical} crítico(s), {warnings} aviso(s). Selecciona un hallazgo para ver qué hacer.";
        UpdateSummary(s.Memory);

        _findings.BeginUpdate();
        _findings.Items.Clear();
        foreach (var f in findings)
        {
            var (label, color) = f.Severity switch
            {
                Severity.Critical => ("Crítico", Color.Firebrick),
                Severity.Warning => ("Aviso", Color.DarkOrange),
                Severity.Info => ("Info", Color.SteelBlue),
                _ => ("OK", Color.SeaGreen),
            };
            _findings.Items.Add(new ListViewItem([label, f.Title]) { Tag = f, ForeColor = color });
        }
        _findings.EndUpdate();
        if (_findings.Items.Count > 0)
            _findings.Items[0].Selected = true;

        _modules.BeginUpdate();
        _modules.Items.Clear();
        foreach (var mod in s.Hardware.Modules)
        {
            uint advertised = Math.Max(mod.RatedSpeedMts, PartNumberDecoder.TryGetRatedSpeed(mod.PartNumber) ?? 0);
            _modules.Items.Add(new ListViewItem([
                string.IsNullOrEmpty(mod.DeviceLocator) ? mod.BankLabel : mod.DeviceLocator,
                Format(mod.CapacityBytes),
                MemoryTypes.Name(mod.SmbiosMemoryType),
                $"{Analyzer.ConfiguredMts(mod)} MT/s",
                advertised == 0 ? "?" : $"{advertised} MT/s",
                mod.Manufacturer,
                mod.PartNumber,
            ]));
        }
        _modules.EndUpdate();

        _processes.BeginUpdate();
        _processes.Items.Clear();
        foreach (var p in s.Processes.Take(200))
        {
            _processes.Items.Add(new ListViewItem([p.Name, p.Pid.ToString(), Format(p.PrivateBytes), Format(p.WorkingSetBytes)]) { Tag = p });
        }
        _processes.EndUpdate();
        _trim.Enabled = _priorityLow.Enabled = _priorityNormal.Enabled = false;

        _startup.BeginUpdate();
        _startup.Items.Clear();
        foreach (var e in s.Startup.OrderByDescending(e => e.Enabled).ThenByDescending(e => e.RunningPrivateBytes))
        {
            _startup.Items.Add(new ListViewItem([
                e.Name,
                e.Enabled ? "Activado" : "Desactivado",
                StartupManager.Where(e),
                e.Enabled && e.RunningPrivateBytes > 0 ? Format(e.RunningPrivateBytes) : "-",
                e.Command,
            ]) { Tag = e, ForeColor = e.Enabled ? SystemColors.WindowText : SystemColors.GrayText });
        }
        _startup.EndUpdate();
        UpdateStartupButtons();
    }

    private void ShowSelectedFinding()
    {
        if (_findings.SelectedItems.Count == 0 || _findings.SelectedItems[0].Tag is not Finding f)
        {
            _detail.Text = "";
            _fix.Enabled = false;
            return;
        }

        var body = new List<string> { "", f.Detail };
        if (f.Recommendation.Length > 0)
            body.AddRange(["", "Qué hacer:", f.Recommendation]);
        if (f.Fix != FixAction.None)
            body.AddRange(["", $"Corrección automática disponible: {Fixes.Describe(f.Fix)}."]);

        _detail.Clear();
        _detail.SelectionFont = _boldFont ??= new Font(_detail.Font, FontStyle.Bold);
        _detail.AppendText(f.Title + "\n");
        _detail.SelectionFont = _detail.Font;
        _detail.AppendText(string.Join("\n", body).ReplaceLineEndings("\n"));
        _detail.Select(0, 0);
        _fix.Enabled = f.Fix != FixAction.None;
    }

    private async Task ApplyFixAsync()
    {
        if (_findings.SelectedItems.Count == 0 || _findings.SelectedItems[0].Tag is not Finding { Fix: not FixAction.None } f)
            return;
        await RunActionAsync($"{Fixes.Describe(f.Fix)}.{Environment.NewLine}{Environment.NewLine}¿Continuar?", needsAdmin: true,
            () => Fixes.Apply(f.Fix, dryRun: false));
    }

    private async Task TrimSelectedAsync()
    {
        if (_processes.SelectedItems.Count == 0 || _processes.SelectedItems[0].Tag is not ProcessInfo p)
            return;
        await RunActionAsync(
            $"¿Recortar la memoria en RAM de {p.Name} (PID {p.Pid})?{Environment.NewLine}{Environment.NewLine}" +
            "El programa sigue funcionando; si vuelve a necesitar esa memoria, se recargará.",
            needsAdmin: false, () => WorkingSetTrimmer.Trim(p.Pid.ToString(), dryRun: false));
    }

    private async Task SetPrioritySelectedAsync(MemoryPriority priority)
    {
        if (_processes.SelectedItems.Count == 0 || _processes.SelectedItems[0].Tag is not ProcessInfo p)
            return;
        await RunActionAsync(
            $"¿Poner la prioridad de memoria '{MemoryPriorityManager.Name(priority)}' a {p.Name} (PID {p.Pid})?",
            needsAdmin: false, () => MemoryPriorityManager.Set(p.Pid.ToString(), priority, dryRun: false));
    }

    private void UpdateStartupButtons()
    {
        var entry = _startup.SelectedItems.Count == 1 ? _startup.SelectedItems[0].Tag as StartupEntry : null;
        _startupDisable.Enabled = entry is { Enabled: true };
        _startupEnable.Enabled = entry is { Enabled: false };
    }

    private async Task SetStartupSelectedAsync(bool enable)
    {
        if (_startup.SelectedItems.Count == 0 || _startup.SelectedItems[0].Tag is not StartupEntry e)
            return;
        await RunActionAsync(
            $"¿{(enable ? "Activar" : "Desactivar")} '{e.Name}' al inicio de Windows?",
            needsAdmin: e.Scope == StartupScope.Machine, () => StartupManager.SetEnabled(e.Name, enable, dryRun: false));
    }

    /// <summary>Confirm → run off the UI thread → report → refresh. Offers elevation instead of failing.</summary>
    private async Task RunActionAsync(string confirmation, bool needsAdmin, Func<ActionResult> action)
    {
        if (needsAdmin && !_elevated)
        {
            var answer = MessageBox.Show(this,
                "Esta acción necesita permisos de administrador. ¿Reiniciar MemOptimizer como administrador?",
                "Se requiere administrador", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
            if (answer == DialogResult.Yes)
                RelaunchElevated();
            return;
        }
        if (MessageBox.Show(this, confirmation, "Confirmar", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;

        SetBusy(true, "Aplicando…");
        ActionResult result;
        try
        {
            result = await Task.Run(action);
        }
        catch (Exception e) // UI boundary: e.g. the backup folder is not writable
        {
            result = new ActionResult(false, e.Message);
        }
        finally
        {
            SetBusy(false, null);
        }

        string message = result.RebootRequired ? $"{result.Message}{Environment.NewLine}{Environment.NewLine}Reinicia Windows para aplicarlo." : result.Message;
        MessageBox.Show(this, message, result.Success ? "Hecho" : "No se pudo completar",
            MessageBoxButtons.OK, result.Success ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        await ScanAsync(leakSeconds: 0);
    }

    private void Export()
    {
        if (_snapshot is null)
            return;
        using var dialog = new SaveFileDialog
        {
            FileName = $"memoptimizer-{_snapshot.Timestamp:yyyyMMdd-HHmmss}.json",
            Filter = "Informe JSON (*.json)|*.json",
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;
        File.WriteAllText(dialog.FileName, ReportJson.Serialize(_snapshot, _currentFindings, _currentLeaks));
        _status.Text = $"Informe guardado en {dialog.FileName}.";
    }

    private void RelaunchElevated()
    {
        try
        {
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true, Verb = "runas" })?.Dispose();
            Close();
        }
        catch (Win32Exception e) when (e.NativeErrorCode == ErrorCancelled)
        {
            _status.Text = "Elevación cancelada.";
        }
    }

    /// <summary>Live memory line; the slower full scan only runs on demand.</summary>
    private async Task RefreshLiveAsync()
    {
        if (_busy || _refreshing || _snapshot is null)
            return;
        _refreshing = true;
        try
        {
            UpdateSummary(await Task.Run(MemoryProbe.Collect));
        }
        catch (Exception)
        {
            // A missed live sample is harmless; the next tick retries.
        }
        finally
        {
            _refreshing = false;
        }
    }

    private void UpdateSummary(MemoryStatus m)
    {
        _summary.Text =
            $"RAM {Format(m.TotalBytes)}  ·  en uso {Format(m.UsedBytes)}  ·  disponible {Format(m.AvailableBytes)} ({Percent(m.AvailableBytes / (double)m.TotalBytes)})  ·  " +
            $"libre {Format(m.FreeAndZeroBytes)}  ·  standby {Format(m.StandbyBytes)}  ·  comprometida {Format(m.CommittedBytes)} de {Format(m.CommitLimitBytes)}{Environment.NewLine}" +
            _summaryStatus;
    }

    private void SetBusy(bool busy, string? status)
    {
        _busy = busy;
        _scan.Enabled = _leaks.Enabled = _fix.Enabled = !busy;
        if (!busy)
            ShowSelectedFinding(); // restores _fix to the selected finding's state
        _progress.Visible = busy;
        _progress.Style = ProgressBarStyle.Marquee;
        _progress.Value = 0;
        UseWaitCursor = busy;
        if (status is not null)
            _status.Text = status;
    }
}
