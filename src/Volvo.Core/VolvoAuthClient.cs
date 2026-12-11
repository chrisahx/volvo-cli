using System.Text.Json;
using Volvo.Core.Models;

namespace Volvo.Core;

/// <summary>
/// OAuth protocol only. Use an HttpClient with redirects disabled and a finite timeout.
/// Authentication method and scopes must be confirmed against the registered app.
/// </summary>
public sealed class VolvoAuthClient(HttpClient http, TimeProvider? clock = null)
{
    public const string ExpectedIssuer = "https://auth.volvocars.com/realms/volvocars";
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    public async Task<OAuthEndpoints> DiscoverAsync(CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            ExpectedIssuer + "/.well-known/openid-configuration"
        );
        using var response = await OAuthResponse.SendAsync(http, request, cancellationToken);
        using var document = await OAuthResponse.ReadAsync(response, cancellationToken);
        var root = document.RootElement;
        if (OAuthTokenResponse.Text(root, "issuer") != ExpectedIssuer || !SupportsPkce(root))
            throw new VolvoApiException(null, "untrusted_discovery");
        return new OAuthEndpoints(
            TrustedEndpoint(OAuthTokenResponse.Text(root, "authorization_endpoint")),
            TrustedEndpoint(OAuthTokenResponse.Text(root, "token_endpoint"))
        );
    }

    public OAuthTransaction BeginAuthorization(
        OAuthEndpoints endpoints,
        string clientId,
        Uri redirectUri,
        IEnumerable<string> approvedScopes
    ) =>
        new(
            TrustedEndpoint(endpoints.AuthorizationEndpoint.AbsoluteUri),
            clientId,
            redirectUri,
            approvedScopes
        );

    public Task<VolvoTokens> ExchangeCodeAsync(
        OAuthEndpoints endpoints,
        OAuthTransaction transaction,
        Uri callback,
        VolvoClientCredentials credentials,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (credentials.ClientId != transaction.ClientId)
            throw new ArgumentException(
                "Use the client that began this authorization transaction."
            );
        var (code, verifier) = transaction.Consume(callback);
        return TokenAsync(
            endpoints,
            credentials,
            [
                new("grant_type", "authorization_code"),
                new("code", code),
                new("redirect_uri", transaction.RedirectUri.AbsoluteUri),
                new("code_verifier", verifier),
            ],
            null,
            cancellationToken
        );
    }

    public Task<VolvoTokens> RefreshAsync(
        OAuthEndpoints endpoints,
        string refreshToken,
        VolvoClientCredentials credentials,
        CancellationToken cancellationToken = default
    ) =>
        TokenAsync(
            endpoints,
            credentials,
            [new("grant_type", "refresh_token"), new("refresh_token", refreshToken)],
            refreshToken,
            cancellationToken
        );

    private async Task<VolvoTokens> TokenAsync(
        OAuthEndpoints endpoints,
        VolvoClientCredentials credentials,
        List<KeyValuePair<string, string>> values,
        string? oldRefreshToken,
        CancellationToken ct
    )
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            TrustedEndpoint(endpoints.TokenEndpoint.AbsoluteUri)
        );
        credentials.Apply(request, values);
        request.Content = new FormUrlEncodedContent(values);
        // Code exchange and refresh are never replayed, including after ambiguous failures.
        using var response = await OAuthResponse.SendAsync(http, request, ct);
        using var document = await OAuthResponse.ReadAsync(response, ct);
        return OAuthTokenResponse.Parse(document.RootElement, oldRefreshToken, _clock.GetUtcNow());
    }

    private static bool SupportsPkce(JsonElement root) =>
        root.ValueKind == JsonValueKind.Object
        && root.TryGetProperty("code_challenge_methods_supported", out var value)
        && value.ValueKind == JsonValueKind.Array
        && value
            .EnumerateArray()
            .Any(v => v.ValueKind == JsonValueKind.String && v.GetString() == "S256");

    private static Uri TrustedEndpoint(string? value)
    {
        if (
            !Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || uri.Scheme != "https"
            || uri.Host != "auth.volvocars.com"
            || !uri.IsDefaultPort
            || uri.UserInfo.Length != 0
            || uri.Query.Length != 0
            || uri.Fragment.Length != 0
            || !uri.AbsolutePath.StartsWith("/realms/volvocars/", StringComparison.Ordinal)
        )
            throw new VolvoApiException(null, "untrusted_discovery");
        return uri;
    }
}

public sealed record OAuthEndpoints(Uri AuthorizationEndpoint, Uri TokenEndpoint);
