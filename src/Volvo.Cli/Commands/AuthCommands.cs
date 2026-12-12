using System.ComponentModel;
using Spectre.Console.Cli;
using Volvo.Cli.Auth;
using Volvo.Cli.Output;

namespace Volvo.Cli.Commands;

internal sealed class LoginSettings : CommandSettings
{
    [CommandOption("--manual")]
    [Description(
        "Paste the complete callback URL into a hidden prompt; no listener/certificate. Mutually exclusive with --no-browser."
    )]
    public bool Manual { get; init; }

    [CommandOption("--no-browser")]
    [Description(
        "Keep the trusted-certificate HTTPS listener; print the URL for a browser/SSH tunnel. Mutually exclusive with --manual."
    )]
    public bool NoBrowser { get; init; }
}

internal sealed class Login(LoginFlow flow, CommandOutput output) : AsyncCommand<LoginSettings>
{
    public override async Task<int> ExecuteAsync(
        CommandContext context,
        LoginSettings settings,
        CancellationToken cancellationToken
    ) => output.Data(await flow.LoginAsync(settings.Manual, settings.NoBrowser, cancellationToken));
}

internal sealed class Refresh(LocalAuth auth, CommandOutput output) : AsyncCommand
{
    public override async Task<int> ExecuteAsync(
        CommandContext context,
        CancellationToken cancellationToken
    ) => output.Data(await auth.RefreshNowAsync(cancellationToken));
}

internal sealed class Status(LocalAuth auth, CommandOutput output) : AsyncCommand
{
    public override async Task<int> ExecuteAsync(
        CommandContext context,
        CancellationToken cancellationToken
    ) => output.Data(await auth.StatusAsync(cancellationToken));
}

internal sealed class Logout(LocalAuth auth, CommandOutput output) : AsyncCommand
{
    public override async Task<int> ExecuteAsync(
        CommandContext context,
        CancellationToken cancellationToken
    ) => output.Data(await auth.LogoutAsync(cancellationToken));
}
