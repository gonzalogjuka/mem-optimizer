using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using static MemOptimizer.Core.Native.NativeMethods;

namespace MemOptimizer.Core.Native;

/// <summary>
/// Lets a console program run as administrator from a normal terminal. An elevated process always starts in its
/// own window, so the elevated copy (hidden) joins the caller's console and writes to the caller's own output
/// handles. Colors, pipes, redirections and the exit code work as if nothing had been elevated.
/// </summary>
public static class ElevatedConsole
{
    private const string Marker = "--elevated-child";
    private const int ErrorCancelled = 1223; // the user declined the UAC prompt

    /// <summary>Runs this program again as administrator and waits for it. Null means permission was not granted.</summary>
    public static int? Relaunch(string[] args)
    {
        var psi = new ProcessStartInfo(Environment.ProcessPath!)
        {
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden,
        };
        psi.ArgumentList.Add(Marker);
        psi.ArgumentList.Add(Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
        psi.ArgumentList.Add(GetStdHandle(STD_OUTPUT_HANDLE).ToString(CultureInfo.InvariantCulture));
        psi.ArgumentList.Add(GetStdHandle(STD_ERROR_HANDLE).ToString(CultureInfo.InvariantCulture));
        psi.ArgumentList.Add(Environment.CurrentDirectory);
        foreach (var arg in args)
            psi.ArgumentList.Add(arg);

        try
        {
            using var child = Process.Start(psi)!;
            child.WaitForExit();
            return child.ExitCode;
        }
        catch (Win32Exception e) when (e.NativeErrorCode == ErrorCancelled)
        {
            return null;
        }
    }

    /// <summary>
    /// In the elevated copy, connects to the caller and strips the internal arguments. Must run before anything
    /// touches <see cref="Console"/>, which caches its handles.
    /// </summary>
    public static bool TryJoinCaller(ref string[] args)
    {
        if (args is not [Marker, var pidText, var outText, var errText, var directory, .. var rest]
            || !int.TryParse(pidText, out int pid) || !nint.TryParse(outText, out nint output) || !nint.TryParse(errText, out nint error))
        {
            return false;
        }
        args = rest;

        // Needed when the administrator is a different account from the caller's.
        Privileges.TryEnable("SeDebugPrivilege", out _);
        using var caller = OpenProcess(PROCESS_DUP_HANDLE, false, pid);
        if (caller.IsInvalid)
            return true;

        FreeConsole();
        AttachConsole((uint)pid); // fails harmlessly if the caller has no console, only pipes
        Redirect(STD_OUTPUT_HANDLE, output);
        Redirect(STD_ERROR_HANDLE, error);
        Environment.CurrentDirectory = directory;

        // Without this, 'monitor' would keep running unseen if the caller is killed.
        new Thread(() =>
        {
            try
            {
                using var process = Process.GetProcessById(pid);
                process.WaitForExit();
            }
            catch (ArgumentException)
            {
                // Already gone.
            }
            Environment.Exit(1);
        }) { IsBackground = true }.Start();
        return true;

        void Redirect(int which, nint handle)
        {
            if (DuplicateHandle(caller, handle, GetCurrentProcess(), out nint copy, 0, false, DUPLICATE_SAME_ACCESS))
                SetStdHandle(which, copy);
        }
    }
}
