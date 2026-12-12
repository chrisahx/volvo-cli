namespace Volvo.Cli.Auth;

// Host adapters are injectable for fully offline command tests; production creates its own HTTP client.
internal sealed class AuthRuntime(
    HttpClient http,
    ILoginInteraction interaction,
    ILoginCallbackHost callbackHost
)
{
    internal HttpClient Http { get; } = http;
    internal ILoginInteraction Interaction { get; } = interaction;
    internal ILoginCallbackHost CallbackHost { get; } = callbackHost;
    internal TimeProvider Clock { get; init; } = TimeProvider.System;
    internal TimeSpan LoginTimeout { get; init; } = TimeSpan.FromMinutes(5);
}
