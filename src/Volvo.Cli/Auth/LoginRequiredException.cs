namespace Volvo.Cli.Auth;

internal sealed class LoginRequiredException(string message) : Exception(message);
