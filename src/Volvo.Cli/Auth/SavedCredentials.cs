using Volvo.Core.Models;

namespace Volvo.Cli.Auth;

// All fields, including client ID and token metadata, are encrypted as one payload.
internal sealed class SavedCredentials
{
    public required string ClientId { get; init; }
    public required string ClientSecret { get; init; }
    public required string ApiKey { get; init; }
    public required VolvoTokens Tokens { get; init; }
}
