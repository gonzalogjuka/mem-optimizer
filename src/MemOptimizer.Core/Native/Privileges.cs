using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using static MemOptimizer.Core.Native.NativeMethods;

namespace MemOptimizer.Core.Native;

public static class Elevation
{
    public static bool IsElevated
    {
        get
        {
            using var identity = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }
    }
}

internal static class Privileges
{
    /// <summary>Enables a privilege the token already holds (admins hold it but it starts disabled).</summary>
    internal static bool TryEnable(string privilege, out string error)
    {
        using var self = Process.GetCurrentProcess();
        if (!OpenProcessToken(self.Handle, TOKEN_ADJUST_PRIVILEGES | TOKEN_QUERY, out var token))
        {
            error = $"OpenProcessToken falló (error {Marshal.GetLastWin32Error()}).";
            return false;
        }

        using (token)
        {
            if (!LookupPrivilegeValue(null, privilege, out var luid))
            {
                error = $"Privilegio desconocido {privilege} (error {Marshal.GetLastWin32Error()}).";
                return false;
            }

            var tp = new TOKEN_PRIVILEGES { PrivilegeCount = 1, Luid = luid, Attributes = SE_PRIVILEGE_ENABLED };
            bool ok = AdjustTokenPrivileges(token, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero);
            int lastError = Marshal.GetLastWin32Error();
            if (!ok || lastError == ERROR_NOT_ALL_ASSIGNED)
            {
                error = $"No se pudo habilitar {privilege}: la cuenta no lo tiene asignado (error {lastError}).";
                return false;
            }
        }

        error = "";
        return true;
    }
}
