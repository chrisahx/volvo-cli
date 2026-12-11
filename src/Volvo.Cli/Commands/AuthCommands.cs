using System.ComponentModel;
using Spectre.Console.Cli;
using Volvo.Cli.Auth;
using Volvo.Cli.Output;

namespace Volvo.Cli.Commands;

internal sealed class LoginSettings : CommandSettings
{
    [CommandOption("--manual")]
    [Description("Manual callback completion (requires owner-verified Volvo registration).")]
    public bool Manual { get; init; }
}

internal sealed class Login : Command<LoginSettings>
{
    public override int Execute(
        CommandContext context,
        LoginSettings settings,
        CancellationToken cancellationToken
    ) => throw new ContractPendingException();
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
