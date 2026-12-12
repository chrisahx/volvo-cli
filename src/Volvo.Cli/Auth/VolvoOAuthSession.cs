using Volvo.Core;
using Volvo.Core.Models;

namespace Volvo.Cli.Auth;

// One deadline per OAuth operation, including streamed bodies. No retry/replay policy.
internal sealed class VolvoOAuthSession(VolvoAuthClient auth)
{
    private static readonly OAuthEndpoints RefreshEndpoints = new(
        new(VolvoAuthClient.ExpectedIssuer + "/protocol/openid-connect/auth"),
        new(VolvoAuthClient.ExpectedIssuer + "/protocol/openid-connect/token")
    );

    internal async Task<OAuthEndpoints> DiscoverAsync(CancellationToken ct)
    {
        using var deadline = Deadline(ct);
        return await auth.DiscoverAsync(deadline.Token);
    }

    internal async Task<VolvoTokens> ExchangeAsync(
        OAuthEndpoints endpoints,
        OAuthTransaction transaction,
        Uri callback,
        VolvoClientCredentials credentials,
        CancellationToken ct
    )
    {
        using var deadline = Deadline(ct);
        return await auth.ExchangeCodeAsync(
            endpoints,
            transaction,
            callback,
            credentials,
            deadline.Token
        );
    }

    internal async Task<VolvoTokens> RefreshAsync(SavedCredentials saved, CancellationToken ct)
    {
        using var deadline = Deadline(ct);
        // Current official contract fixes this trusted destination; refresh needs no discovery call.
        return await auth.RefreshAsync(
            RefreshEndpoints,
            saved.Tokens.RefreshToken!,
            new VolvoClientCredentials
            {
                ClientId = saved.ClientId,
                ClientSecret = saved.ClientSecret,
                Authentication = ClientAuthentication.Basic,
            },
            deadline.Token
        );
    }

    private static CancellationTokenSource Deadline(CancellationToken ct)
    {
        var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(30));
        return deadline;
    }
}
