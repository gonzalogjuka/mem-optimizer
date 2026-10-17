namespace MemOptimizer.Core.Actions;

public static class AppPaths
{
    public static string DataDir { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MemOptimizer");

    public static string BackupDir => Path.Combine(DataDir, "backups");
    public static string LogFile => Path.Combine(DataDir, "actions.log");
}

/// <summary>Append-only audit trail of every action, including simulations.</summary>
public static class ActionLog
{
    private static readonly object Gate = new();

    public static ActionResult Record(string action, bool dryRun, ActionResult result)
    {
        string line = string.Join('\t',
            DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            action,
            dryRun ? "simulación" : "real",
            result.Success ? "ok" : "error",
            result.Message.ReplaceLineEndings(" "));
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(AppPaths.DataDir);
                File.AppendAllText(AppPaths.LogFile, line + Environment.NewLine);
            }
        }
        catch (IOException)
        {
            // Logging must never turn a successful action into a failure.
        }
        catch (UnauthorizedAccessException)
        {
        }
        return result;
    }
}
