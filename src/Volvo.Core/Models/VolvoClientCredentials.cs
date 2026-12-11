using System.Net.Http.Headers;
using System.Text;

namespace Volvo.Core.Models;

/// <summary>Confidential app credentials; keep server-side. Never print or log this object.</summary>
public sealed class VolvoClientCredentials
{
    public required string ClientId { get; init; }
    public required string ClientSecret { get; init; }
    public required ClientAuthentication Authentication { get; init; }

    internal void Apply(HttpRequestMessage request, List<KeyValuePair<string, string>> form)
    {
        if (string.IsNullOrWhiteSpace(ClientId) || string.IsNullOrWhiteSpace(ClientSecret))
            throw new ArgumentException("Client credentials are required.");
        switch (Authentication)
        {
            case ClientAuthentication.Basic:
                var basic =
                    OAuthTransaction.Encode(ClientId) + ":" + OAuthTransaction.Encode(ClientSecret);
                request.Headers.Authorization = new AuthenticationHeaderValue(
                    "Basic",
                    Convert.ToBase64String(Encoding.UTF8.GetBytes(basic))
                );
                break;
            case ClientAuthentication.Post:
                form.Add(new("client_id", ClientId));
                form.Add(new("client_secret", ClientSecret));
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(Authentication));
        }
    }
}
