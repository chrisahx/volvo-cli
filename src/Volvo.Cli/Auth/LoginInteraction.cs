using System.Diagnostics;

namespace Volvo.Cli.Auth;

internal interface ILoginInteraction
{
    bool IsInteractive { get; }
    ValueTask<string> ReadSecretAsync(string prompt, CancellationToken ct);
    void WriteLine(string text);
    void OpenBrowser(Uri authorizationUri);
}

internal sealed class TerminalLoginInteraction(TextWriter output) : ILoginInteraction
{
    public bool IsInteractive =>
        !Console.IsInputRedirected && !Console.IsOutputRedirected && !Console.IsErrorRedirected;

    public async ValueTask<string> ReadSecretAsync(string prompt, CancellationToken ct)
    {
        if (!IsInteractive)
            throw new AuthFlowException(
                "authorization_required",
                "Run volvo auth login in an interactive terminal; use --manual on headless systems. JSON and redirected input cannot complete consent.",
                3
            );
        using var echo = TerminalEchoGuard.Enter();
        output.Write(prompt + ": ");
        using var value = new SecretInputBuffer();
        try
        {
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                if (!Console.KeyAvailable)
                {
                    await Task.Delay(25, ct);
                    continue;
                }
                if (value.Push(Console.ReadKey(intercept: true)))
                    return value.Value;
            }
        }
        finally
        {
            output.WriteLine();
        }
    }

    public void WriteLine(string text) => output.WriteLine(text);

    public void OpenBrowser(Uri authorizationUri)
    {
        try
        {
            using var process = Process.Start(
                new ProcessStartInfo(authorizationUri.AbsoluteUri) { UseShellExecute = true }
            );
            // A null process may mean the OS reused an existing browser successfully.
        }
        catch (Exception ex)
            when (ex
                    is System.ComponentModel.Win32Exception
                        or InvalidOperationException
                        or PlatformNotSupportedException
                        or IOException
            )
        {
            throw new AuthFlowException(
                "browser_unavailable",
                "Could not launch the browser. Retry volvo auth login --manual in an interactive terminal."
            );
        }
    }
}
