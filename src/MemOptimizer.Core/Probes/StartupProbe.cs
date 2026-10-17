using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace MemOptimizer.Core.Probes;

/// <summary>
/// Startup locations and the StartupApproved flags Task Manager uses to enable/disable them.
/// Nothing is ever deleted: disabling only flips the approval flag.
/// </summary>
public static partial class StartupConfig
{
    public const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string Run32Key = @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run";
    public const string ApprovedRoot = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved";

    public static string ApprovedKey(StartupSource source) => source switch
    {
        StartupSource.Run => $@"{ApprovedRoot}\Run",
        StartupSource.Run32 => $@"{ApprovedRoot}\Run32",
        _ => $@"{ApprovedRoot}\StartupFolder",
    };

    public static RegistryKey Hive(StartupScope scope) => scope == StartupScope.User ? Registry.CurrentUser : Registry.LocalMachine;

    /// <summary>Missing value = enabled. Otherwise the low bit of byte 0 is set when disabled (0x03, 0x07).</summary>
    public static bool IsEnabled(byte[]? approval) => approval is not { Length: > 0 } || (approval[0] & 1) == 0;

    /// <summary>Exactly what Task Manager writes: flag + FILETIME of the change (zero when enabled).</summary>
    public static byte[] ApprovalValue(bool enabled, DateTime nowUtc)
    {
        var value = new byte[12];
        value[0] = enabled ? (byte)0x02 : (byte)0x03;
        if (!enabled)
            BitConverter.GetBytes(nowUtc.ToFileTimeUtc()).CopyTo(value, 4);
        return value;
    }

    /// <summary>Process name (no extension) a startup command launches.</summary>
    public static string ExecutableName(string command)
    {
        string cmd = Environment.ExpandEnvironmentVariables(command.Trim());

        // Squirrel installers (Discord, Slack...) start "Update.exe --processStart App.exe".
        var squirrel = SquirrelTarget().Match(cmd);
        if (squirrel.Success)
            return Path.GetFileNameWithoutExtension(squirrel.Groups["exe"].Value);

        string path;
        if (cmd.StartsWith('"'))
        {
            int end = cmd.IndexOf('"', 1);
            path = end > 0 ? cmd[1..end] : cmd[1..];
        }
        else
        {
            int exe = cmd.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            path = exe >= 0 ? cmd[..(exe + 4)] : cmd.Split(' ', 2)[0];
        }
        return Path.GetFileNameWithoutExtension(path);
    }

    [GeneratedRegex(@"--processStart\s+""?(?<exe>[^""\s]+\.exe)", RegexOptions.IgnoreCase)]
    private static partial Regex SquirrelTarget();
}

public static class StartupProbe
{
    private static readonly (StartupScope Scope, StartupSource Source, string Key)[] RegistrySources =
    [
        (StartupScope.User, StartupSource.Run, StartupConfig.RunKey),
        (StartupScope.Machine, StartupSource.Run, StartupConfig.RunKey),
        (StartupScope.Machine, StartupSource.Run32, StartupConfig.Run32Key),
    ];

    public static string StartupFolder(StartupScope scope) => Environment.GetFolderPath(
        scope == StartupScope.User ? Environment.SpecialFolder.Startup : Environment.SpecialFolder.CommonStartup);

    public static List<StartupEntry> Collect(IReadOnlyList<ProcessInfo> processes)
    {
        var memoryByName = processes
            .GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Aggregate(0UL, (s, p) => s + p.PrivateBytes), StringComparer.OrdinalIgnoreCase);

        var entries = new List<(string Name, string Command, StartupScope Scope, StartupSource Source)>();
        foreach (var (scope, source, keyPath) in RegistrySources)
        {
            using var key = StartupConfig.Hive(scope).OpenSubKey(keyPath);
            if (key is null)
                continue;
            foreach (var name in key.GetValueNames())
            {
                if (key.GetValue(name) is string command && command.Length > 0)
                    entries.Add((name, command, scope, source));
            }
        }

        foreach (var scope in new[] { StartupScope.User, StartupScope.Machine })
        {
            string folder = StartupFolder(scope);
            if (!Directory.Exists(folder))
                continue;
            foreach (var file in Directory.EnumerateFiles(folder))
            {
                if (Path.GetFileName(file).Equals("desktop.ini", StringComparison.OrdinalIgnoreCase))
                    continue;
                entries.Add((Path.GetFileName(file), ResolveShortcut(file), scope, StartupSource.Folder));
            }
        }

        return entries.Select(e =>
        {
            using var approved = StartupConfig.Hive(e.Scope).OpenSubKey(StartupConfig.ApprovedKey(e.Source));
            bool enabled = StartupConfig.IsEnabled(approved?.GetValue(e.Name) as byte[]);
            string exe = StartupConfig.ExecutableName(e.Command);
            return new StartupEntry(e.Name, e.Command, e.Scope, e.Source, enabled, exe, memoryByName.GetValueOrDefault(exe));
        }).ToList();
    }

    /// <summary>"target args" for .lnk files via the WScript.Shell COM object; the file path otherwise.</summary>
    private static string ResolveShortcut(string file)
    {
        if (!file.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
            return file;
        try
        {
            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType is null)
                return file;
            object shell = Activator.CreateInstance(shellType)!;
            object link = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, [file])!;
            var linkType = link.GetType();
            string target = (string)linkType.InvokeMember("TargetPath", BindingFlags.GetProperty, null, link, null)!;
            string args = (string)linkType.InvokeMember("Arguments", BindingFlags.GetProperty, null, link, null)!;
            System.Runtime.InteropServices.Marshal.FinalReleaseComObject(link);
            System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell);
            return target.Length == 0 ? file : $"\"{target}\" {args}".TrimEnd();
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or TargetInvocationException)
        {
            return file;
        }
    }
}
