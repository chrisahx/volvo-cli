using Volvo.Core.Models;

namespace Volvo.Cli.Auth;

internal sealed class LoginConfiguration
{
    private static readonly string[] ApprovedScopes =
    [
        "openid",
        "conve:battery_charge_level",
        "conve:brake_status",
        "conve:command_accessibility",
        "conve:commands",
        "conve:diagnostics_engine_status",
        "conve:diagnostics_workshop",
        "conve:doors_status",
        "conve:engine_status",
        "conve:fuel_status",
        "conve:lock_status",
        "conve:odometer_status",
        "conve:trip_statistics",
        "conve:tyre_status",
        "conve:vehicle_relation",
        "conve:warnings",
        "conve:windows_status",
        "energy:capability:read",
        "energy:state:read",
        "location:read",
    ];

    internal required VolvoClientCredentials Client { get; init; }
    internal required string ApiKey { get; init; }
    internal required string[] Scopes { get; init; }

    internal static async Task<LoginConfiguration> ReadAsync(
        Func<string, string?> environment,
        ILoginInteraction interaction,
        CancellationToken ct
    )
    {
        return new LoginConfiguration
        {
            Client = new VolvoClientCredentials
            {
                ClientId = await ReadValueAsync(
                    "VOLVO_CLIENT_ID",
                    "Volvo client ID",
                    environment,
                    interaction,
                    ct
                ),
                ClientSecret = await ReadValueAsync(
                    "VOLVO_CLIENT_SECRET",
                    "Volvo client secret",
                    environment,
                    interaction,
                    ct
                ),
                Authentication = ClientAuthentication.Basic,
            },
            ApiKey = await ReadValueAsync(
                "VOLVO_API_KEY",
                "VCC API key",
                environment,
                interaction,
                ct
            ),
            Scopes = [.. ApprovedScopes],
        };
    }

    private static async ValueTask<string> ReadValueAsync(
        string name,
        string prompt,
        Func<string, string?> environment,
        ILoginInteraction interaction,
        CancellationToken ct
    )
    {
        var value = environment(name) ?? await interaction.ReadSecretAsync(prompt, ct);
        if (string.IsNullOrWhiteSpace(value) || value.Any(char.IsControl))
            throw new AuthFlowException(
                "invalid_credentials",
                "Client ID, client secret and VCC API key must be nonempty and contain no control characters.",
                2
            );
        return value;
    }
}
