using System.Diagnostics;

namespace MemOptimizer.Core.Actions;

/// <summary>Runs built-in Windows tools by absolute System32 path (never through PATH from an elevated process).</summary>
internal static class SystemTool
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

    internal static string Path(string relative) => System.IO.Path.Combine(Environment.SystemDirectory, relative);

    internal static string PowerShell => Path(@"WindowsPowerShell\v1.0\powershell.exe");

    /// <summary>Returns null on success, otherwise a readable error.</summary>
    internal static string? Run(string exe, params string[] args)
    {
        var psi = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
        };
        foreach (var arg in args)
            psi.ArgumentList.Add(arg);

        using var process = Process.Start(psi)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(Timeout))
        {
            process.Kill();
            return $"{System.IO.Path.GetFileName(exe)} no respondió en {Timeout.TotalSeconds:0} s.";
        }
        if (process.ExitCode == 0)
            return null;
        string output = (stderr.Result.Trim() + " " + stdout.Result.Trim()).Trim();
        return $"{System.IO.Path.GetFileName(exe)} falló (código {process.ExitCode}): {output}";
    }
}
