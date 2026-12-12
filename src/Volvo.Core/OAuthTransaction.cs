using System.Security.Cryptography;
using System.Text;

namespace Volvo.Core;

/// <summary>Single-use in-memory PKCE transaction. Never persist or log this object.</summary>
public sealed class OAuthTransaction
{
    private readonly string _state = RandomValue();
    private readonly string _verifier = RandomValue();
    private int _consumed;
    internal string ClientId { get; }
    public Uri RedirectUri { get; }
    public Uri AuthorizationUri { get; }

    internal OAuthTransaction(
        Uri endpoint,
        string clientId,
        Uri redirectUri,
        IEnumerable<string> scopes
    )
    {
        ValidateRedirect(redirectUri);
        RedirectUri = redirectUri;
        ClientId = clientId;
        var scope = string.Join(" ", scopes);
        if (
            string.IsNullOrWhiteSpace(clientId)
            || string.IsNullOrWhiteSpace(scope)
            || scope.Any(c => c < 0x20 || c > 0x7e || c is '"' or '\\')
        )
            throw new ArgumentException("A client ID and approved scopes are required.");
        var challenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(_verifier)));
        AuthorizationUri = new Uri(
            endpoint.AbsoluteUri
                + "?"
                + Form([
                    new("response_type", "code"),
                    new("client_id", clientId),
                    new("redirect_uri", redirectUri.AbsoluteUri),
                    new("scope", scope),
                    new("state", _state),
                    new("code_challenge", challenge),
                    new("code_challenge_method", "S256"),
                ])
        );
    }

    /// <summary>Validate a callback without consuming its code. Never log the callback URI.</summary>
    public void ValidateCallback(Uri callback) => _ = ValidateParameters(callback);

    private Dictionary<string, string> ValidateParameters(Uri callback)
    {
        if (!SameDestination(callback, RedirectUri))
            throw new VolvoApiException(null, "invalid_callback");
        var parameters = ParseQuery(callback.Query);
        if (
            !parameters.TryGetValue("state", out var state)
            || !CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(state),
                Encoding.UTF8.GetBytes(_state)
            )
        )
            throw new VolvoApiException(null, "invalid_state");
        if (parameters.ContainsKey("error") && parameters.ContainsKey("code"))
            throw new VolvoApiException(null, "invalid_callback");
        if (
            !parameters.ContainsKey("error")
            && (
                !parameters.TryGetValue("code", out var value)
                || string.IsNullOrWhiteSpace(value)
                || value.Length > 8192
            )
        )
            throw new VolvoApiException(null, "invalid_callback");
        return parameters;
    }

    internal (string Code, string Verifier) Consume(Uri callback)
    {
        var parameters = ValidateParameters(callback);
        if (Interlocked.Exchange(ref _consumed, 1) != 0)
            throw new VolvoApiException(null, "authorization_consumed");
        if (parameters.ContainsKey("error"))
            throw new VolvoApiException(null, "consent_denied");
        return (parameters["code"], _verifier);
    }

    private static void ValidateRedirect(Uri uri)
    {
        if (
            !uri.IsAbsoluteUri
            || uri.Scheme != "https"
            || uri.Host != "localhost"
            || uri.UserInfo.Length != 0
            || uri.Query.Length != 0
            || uri.Fragment.Length != 0
            || uri.AbsolutePath != "/callback"
            || uri.Port != 8443
        )
            throw new ArgumentException(
                "Use the registered https://localhost:8443/callback redirect URI."
            );
    }

    private static bool SameDestination(Uri callback, Uri redirect) =>
        callback.IsAbsoluteUri
        && callback.Scheme == redirect.Scheme
        && callback.Host == redirect.Host
        && callback.Port == redirect.Port
        && callback.AbsolutePath == redirect.AbsolutePath
        && callback.UserInfo.Length == 0
        && callback.Fragment.Length == 0;

    private static Dictionary<string, string> ParseQuery(string query)
    {
        if (query.Length > 16384)
            throw new VolvoApiException(null, "invalid_callback");
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var part in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var pair = part.Split('=', 2);
            var key = Uri.UnescapeDataString(pair[0].Replace('+', ' '));
            var value = pair.Length == 2 ? Uri.UnescapeDataString(pair[1].Replace('+', ' ')) : "";
            if (!result.TryAdd(key, value))
                throw new VolvoApiException(null, "invalid_callback");
        }
        return result;
    }

    internal static string Form(IEnumerable<KeyValuePair<string, string>> values) =>
        string.Join("&", values.Select(p => Encode(p.Key) + "=" + Encode(p.Value)));

    internal static string Encode(string value) => Uri.EscapeDataString(value).Replace("%20", "+");

    private static string RandomValue() => Base64Url(RandomNumberGenerator.GetBytes(32));

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
