namespace Volvo.Core.Models;

// Deliberately not a record: generated ToString must not disclose secrets.
public sealed class VolvoTokens
{
    public required string AccessToken { get; init; }
    public string? RefreshToken { get; init; }
    public required DateTimeOffset AccessExpiresAt { get; init; }
    public DateTimeOffset? RefreshExpiresAt { get; init; }
    public string[]? Scopes { get; init; }
}

public enum ClientAuthentication
{
    Basic,
    Post,
}
