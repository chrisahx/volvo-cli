namespace Volvo.Cli.Auth;

internal sealed class AuthFlowException(string code, string message, int exitCode = 1)
    : Exception(message)
{
    internal string Code { get; } = code;
    internal int ExitCode { get; } = exitCode;
}
