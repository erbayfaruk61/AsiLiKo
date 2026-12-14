using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace AsiLiKo.Module.Ring.Services;

/// <summary>
/// Yönetici (High Integrity) yetkisiyle çalışan süreçten, Explorer'ın masaüstü token'ını
/// kopyalayarak normal kullanıcı (Medium Integrity) yetkili alt süreç başlatır.
/// Böylece Windows UIPI engeli olmadan Explorer'dan sürükle-bırak kabul edilebilir.
/// </summary>
public static class UnelevatedProcessLauncher
{
    public static bool IsElevated()
    {
        using var identity = WindowsIdentity.GetCurrent();
        var principal = new WindowsPrincipal(identity);
        return principal.IsInRole(WindowsBuiltInRole.Administrator);
    }

    public static Process? LaunchUnelevated(string exePath, string arguments)
    {
        try
        {
            nint shellHwnd = GetShellWindow();
            if (shellHwnd == nint.Zero) return null;

            GetWindowThreadProcessId(shellHwnd, out uint shellPid);
            if (shellPid == 0) return null;

            nint hShellProcess = OpenProcess(ProcessQueryInformation, false, shellPid);
            if (hShellProcess == nint.Zero) return null;

            try
            {
                if (!OpenProcessToken(hShellProcess, TokenDuplicate, out nint hShellToken))
                    return null;

                try
                {
                    const uint desiredAccess = TokenQuery | TokenAssignPrimary | TokenDuplicate | TokenAdjustDefault | TokenAdjustSessionId;
                    if (!DuplicateTokenEx(hShellToken, desiredAccess, nint.Zero, SecurityImpersonation, TokenPrimary, out nint hPrimaryToken))
                        return null;

                    try
                    {
                        var si = new STARTUPINFO { cb = Marshal.SizeOf<STARTUPINFO>() };
                        string cmdLine = $"\"{exePath}\" {arguments}";
                        string? workDir = System.IO.Path.GetDirectoryName(exePath);

                        if (CreateProcessWithTokenW(
                            hPrimaryToken,
                            0,
                            exePath,
                            cmdLine,
                            0,
                            nint.Zero,
                            workDir,
                            ref si,
                            out var pi))
                        {
                            CloseHandle(pi.hThread);
                            CloseHandle(pi.hProcess);
                            return Process.GetProcessById((int)pi.dwProcessId);
                        }
                    }
                    finally
                    {
                        CloseHandle(hPrimaryToken);
                    }
                }
                finally
                {
                    CloseHandle(hShellToken);
                }
            }
            finally
            {
                CloseHandle(hShellProcess);
            }
        }
        catch
        {
            // Token kopyalanamazsa sessizce fallback'e düş
        }

        return null;
    }

    private const uint ProcessQueryInformation = 0x0400;
    private const uint TokenAssignPrimary = 0x0001;
    private const uint TokenDuplicate = 0x0002;
    private const uint TokenQuery = 0x0008;
    private const uint TokenAdjustDefault = 0x0080;
    private const uint TokenAdjustSessionId = 0x0100;
    private const int SecurityImpersonation = 2;
    private const int TokenPrimary = 1;

    [DllImport("user32.dll")]
    private static extern nint GetShellWindow();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetWindowThreadProcessId(nint hWnd, out uint lpdwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern nint OpenProcess(uint dwDesiredAccess, bool bInheritHandle, uint dwProcessId);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool OpenProcessToken(nint processHandle, uint desiredAccess, out nint tokenHandle);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool DuplicateTokenEx(
        nint hExistingToken,
        uint dwDesiredAccess,
        nint lpTokenAttributes,
        int impersonationLevel,
        int tokenType,
        out nint phNewToken);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CreateProcessWithTokenW(
        nint hToken,
        uint dwLogonFlags,
        string? lpApplicationName,
        string? lpCommandLine,
        uint dwCreationFlags,
        nint lpEnvironment,
        string? lpCurrentDirectory,
        ref STARTUPINFO lpStartupInfo,
        out PROCESS_INFORMATION lpProcessInformation);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(nint hObject);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct STARTUPINFO
    {
        public int cb;
        public string? lpReserved;
        public string? lpDesktop;
        public string? lpTitle;
        public int dwX;
        public int dwY;
        public int dwXSize;
        public int dwYSize;
        public int dwXCountChars;
        public int dwYCountChars;
        public int dwFillAttribute;
        public int dwFlags;
        public short wShowWindow;
        public short cbReserved2;
        public nint lpReserved2;
        public nint hStdInput;
        public nint hStdOutput;
        public nint hStdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PROCESS_INFORMATION
    {
        public nint hProcess;
        public nint hThread;
        public uint dwProcessId;
        public uint dwThreadId;
    }
}
