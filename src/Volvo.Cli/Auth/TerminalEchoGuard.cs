using System.Runtime.InteropServices;

namespace Volvo.Cli.Auth;

// Disable terminal echo before printing a prompt, not only after ReadKey receives its first key.
// Console.KeyAvailable initializes .NET's terminal state before we take/restore our own snapshot.
internal sealed class TerminalEchoGuard : IDisposable
{
    private readonly Action _restore;
    private bool _disposed;

    private TerminalEchoGuard(Action restore) => _restore = restore;

    internal static TerminalEchoGuard Enter()
    {
        try
        {
            _ = Console.KeyAvailable;
            return OperatingSystem.IsWindows() ? Windows() : Unix();
        }
        catch (Exception ex)
            when (ex is IOException or InvalidOperationException or PlatformNotSupportedException)
        {
            throw new AuthFlowException(
                "terminal_unavailable",
                "Could not disable terminal echo safely. Use a real interactive terminal; no credential prompt was displayed."
            );
        }
    }

    private static TerminalEchoGuard Windows()
    {
        var handle = GetStdHandle(-10);
        if (!GetConsoleMode(handle, out var saved) || !SetConsoleMode(handle, saved & ~0x4u))
            throw new IOException();
        return new TerminalEchoGuard(() =>
        {
            if (!SetConsoleMode(handle, saved))
                throw RestoreFailure();
        });
    }

    private static TerminalEchoGuard Unix()
    {
        if (!OperatingSystem.IsLinux() && !OperatingSystem.IsMacOS())
            throw new PlatformNotSupportedException();
        // Opaque storage avoids marshaling two different native termios layouts. Both supported
        // ABIs fit in 256 bytes; only the documented local-flags field is changed.
        var saved = new byte[256];
        if (GetAttributes(0, saved) != 0)
            throw new IOException();
        var hidden = saved.ToArray();
        if (OperatingSystem.IsMacOS())
            BitConverter.TryWriteBytes(
                hidden.AsSpan(24),
                BitConverter.ToUInt64(hidden, 24) & ~(0x8ul | 0x10ul)
            );
        else
            BitConverter.TryWriteBytes(
                hidden.AsSpan(12),
                BitConverter.ToUInt32(hidden, 12) & ~(0x8u | 0x40u)
            );
        if (SetAttributes(0, 0, hidden) != 0)
            throw new IOException();
        return new TerminalEchoGuard(() =>
        {
            if (SetAttributes(0, 0, saved) != 0)
                throw RestoreFailure();
        });
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _restore();
    }

    private static AuthFlowException RestoreFailure() =>
        new(
            "terminal_restore_failed",
            "Could not restore terminal settings. Open a new terminal before retrying authentication."
        );

    [DllImport("libc", EntryPoint = "tcgetattr", SetLastError = true)]
    private static extern int GetAttributes(int descriptor, [Out] byte[] attributes);

    [DllImport("libc", EntryPoint = "tcsetattr", SetLastError = true)]
    private static extern int SetAttributes(int descriptor, int action, byte[] attributes);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GetStdHandle(int standardHandle);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetConsoleMode(IntPtr handle, out uint mode);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetConsoleMode(IntPtr handle, uint mode);
}
