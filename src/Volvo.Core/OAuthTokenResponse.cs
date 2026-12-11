using System.Text.Json;
using Volvo.Core.Models;

namespace Volvo.Core;

internal static class OAuthTokenResponse
{
    internal static VolvoTokens Parse(JsonElement root, string? oldRefreshToken, DateTimeOffset now)
    {
        var access = Text(root, "access_token");
        if (
            string.IsNullOrWhiteSpace(access)
            || !string.Equals(
                Text(root, "token_type"),
                "Bearer",
                StringComparison.OrdinalIgnoreCase
            )
        )
            throw new VolvoApiException(null, "invalid_token_response");
        var seconds = Seconds(root, "expires_in");
        if (seconds is null or 0)
            throw new VolvoApiException(null, "invalid_token_response");
        var refreshSeconds = Seconds(root, "refresh_expires_in");
        return new VolvoTokens
        {
            AccessToken = access,
            RefreshToken = Text(root, "refresh_token") ?? oldRefreshToken,
            AccessExpiresAt = now.AddSeconds(seconds.Value),
            RefreshExpiresAt = refreshSeconds is > 0 ? now.AddSeconds(refreshSeconds.Value) : null,
            Scopes = Text(root, "scope")?.Split(' ', StringSplitOptions.RemoveEmptyEntries),
        };
    }

    private static int? Seconds(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var value))
            return null;
        if (
            value.ValueKind != JsonValueKind.Number
            || !value.TryGetInt32(out var seconds)
            || seconds < 0
        )
            throw new VolvoApiException(null, "invalid_token_response");
        return seconds;
    }

    internal static string? Text(JsonElement root, string name) =>
        root.ValueKind == JsonValueKind.Object
        && root.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
