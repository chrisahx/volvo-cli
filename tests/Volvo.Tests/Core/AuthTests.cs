using System.Net;
using System.Text;
using System.Text.Json;
using Volvo.Core;
using Volvo.Core.Models;

namespace Volvo.Tests.Core;

public sealed class AuthTests
{
    private static readonly OAuthEndpoints Endpoints = new(
        new("https://auth.volvocars.com/realms/volvocars/protocol/openid-connect/auth"),
        new("https://auth.volvocars.com/realms/volvocars/protocol/openid-connect/token")
    );

    [Fact]
    public async Task Discovery_requires_exact_issuer_https_host_and_pkce()
    {
        using var http = Client(_ =>
            Reply(
                $$"""
                {"issuer":"{{VolvoAuthClient.ExpectedIssuer}}","authorization_endpoint":"{{Endpoints.AuthorizationEndpoint}}",
                 "token_endpoint":"{{Endpoints.TokenEndpoint}}","code_challenge_methods_supported":["S256"]}
                """
            )
        );
        Assert.Equal(Endpoints, await new VolvoAuthClient(http).DiscoverAsync());
    }

    [Theory]
    [InlineData("https://evil.example/token")]
    [InlineData("http://auth.volvocars.com/realms/volvocars/token")]
    [InlineData("https://auth.volvocars.com:444/realms/volvocars/token")]
    [InlineData("https://user@auth.volvocars.com/realms/volvocars/token")]
    [InlineData("https://auth.volvocars.com/realms/other/token")]
    public async Task Discovery_rejects_untrusted_endpoint(string token)
    {
        using var http = Client(_ =>
            Reply(
                $$"""
                {"issuer":"{{VolvoAuthClient.ExpectedIssuer}}","authorization_endpoint":"{{Endpoints.AuthorizationEndpoint}}",
                 "token_endpoint":"{{token}}","code_challenge_methods_supported":["S256"]}
                """
            )
        );
        var ex = await Assert.ThrowsAsync<VolvoApiException>(() =>
            new VolvoAuthClient(http).DiscoverAsync()
        );
        Assert.Equal("untrusted_discovery", ex.ErrorCode);
    }

    [Theory]
    [InlineData("https://wrong.example", "S256")]
    [InlineData(VolvoAuthClient.ExpectedIssuer, "plain")]
    public async Task Discovery_rejects_issuer_or_unsupported_pkce(string issuer, string pkce)
    {
        using var http = Client(_ =>
            Reply($$"""{"issuer":"{{issuer}}","code_challenge_methods_supported":["{{pkce}}"]}""")
        );
        Assert.Equal(
            "untrusted_discovery",
            (
                await Assert.ThrowsAsync<VolvoApiException>(() =>
                    new VolvoAuthClient(http).DiscoverAsync()
                )
            ).ErrorCode
        );
    }

    [Fact]
    public async Task Code_exchange_uses_pkce_basic_form_encoding_and_is_single_use()
    {
        var requests = 0;
        string? submitted = null;
        using var http = Client(request =>
        {
            requests++;
            Assert.Equal(Endpoints.TokenEndpoint, request.RequestUri);
            Assert.False(request.Headers.Contains("vcc-api-key"));
            var basic = Encoding.UTF8.GetString(
                Convert.FromBase64String(request.Headers.Authorization!.Parameter!)
            );
            Assert.Equal("id%3A+value:secret%3A%26%2B+value", basic);
            submitted = request.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
            return Reply(
                """{"access_token":"ACCESS","refresh_token":"REFRESH","token_type":"Bearer","expires_in":300,"scope":"read:a read:b"}"""
            );
        });
        var auth = new VolvoAuthClient(http);
        var tx = Begin(auth, "id: value");
        var query = Query(tx.AuthorizationUri.Query);
        Assert.Equal("S256", query["code_challenge_method"]);
        Assert.Equal("code", query["response_type"]);
        var callback = new Uri(
            "https://localhost:8443/callback?state=" + query["state"] + "&code=code%2Bvalue"
        );
        // Listener/manual prevalidation must not consume the code before exchange.
        tx.ValidateCallback(callback);
        tx.ValidateCallback(callback);
        var result = await auth.ExchangeCodeAsync(
            Endpoints,
            tx,
            callback,
            Credentials(ClientAuthentication.Basic, "id: value", "secret:&+ value")
        );
        var form = Query("?" + submitted);
        var challenge = Convert
            .ToBase64String(
                System.Security.Cryptography.SHA256.HashData(
                    Encoding.ASCII.GetBytes(form["code_verifier"])
                )
            )
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
        Assert.Equal(query["code_challenge"], challenge);
        Assert.Equal("code+value", form["code"]);
        Assert.Equal("https://localhost:8443/callback", form["redirect_uri"]);
        Assert.Equal(["read:a", "read:b"], result.Scopes!);
        await Assert.ThrowsAsync<VolvoApiException>(() =>
            auth.ExchangeCodeAsync(
                Endpoints,
                tx,
                callback,
                Credentials(ClientAuthentication.Basic, "id: value")
            )
        );
        Assert.Equal(1, requests);
        Assert.DoesNotContain("ACCESS", result.ToString());
    }

    [Theory]
    [InlineData("http://localhost:8443/callback?state={state}&code=x", "invalid_callback")]
    [InlineData("https://evil.example:8443/callback?state={state}&code=x", "invalid_callback")]
    [InlineData("https://localhost:8443/other?state={state}&code=x", "invalid_callback")]
    [InlineData("https://localhost:8443/callback?state=wrong&code=x", "invalid_state")]
    [InlineData(
        "https://localhost:8443/callback?state={state}&state={state}&code=x",
        "invalid_callback"
    )]
    [InlineData(
        "https://localhost:8443/callback?state={state}&code=x&%63ode=y",
        "invalid_callback"
    )]
    [InlineData(
        "https://localhost:8443/callback?state={state}&code=x#fragment",
        "invalid_callback"
    )]
    [InlineData(
        "https://localhost:8443/callback?state={state}&error=access_denied",
        "consent_denied"
    )]
    public async Task Invalid_callbacks_never_send_code(string url, string expected)
    {
        using var http = Client(_ => throw new InvalidOperationException("Must not send"));
        var auth = new VolvoAuthClient(http);
        var tx = Begin(auth);
        var callback = new Uri(url.Replace("{state}", Query(tx.AuthorizationUri.Query)["state"]));
        var error = await Assert.ThrowsAsync<VolvoApiException>(() =>
            auth.ExchangeCodeAsync(Endpoints, tx, callback, Credentials(ClientAuthentication.Post))
        );
        Assert.Equal(expected, error.ErrorCode);
    }

    [Fact]
    public async Task Ambiguous_code_exchange_is_not_replayed()
    {
        var sends = 0;
        using var http = Client(_ =>
        {
            sends++;
            throw new HttpRequestException("network");
        });
        var auth = new VolvoAuthClient(http);
        var tx = Begin(auth);
        var callback = new Uri(
            "https://localhost:8443/callback?state="
                + Query(tx.AuthorizationUri.Query)["state"]
                + "&code=x"
        );
        await Assert.ThrowsAsync<VolvoApiException>(() =>
            auth.ExchangeCodeAsync(Endpoints, tx, callback, Credentials(ClientAuthentication.Post))
        );
        await Assert.ThrowsAsync<VolvoApiException>(() =>
            auth.ExchangeCodeAsync(Endpoints, tx, callback, Credentials(ClientAuthentication.Post))
        );
        Assert.Equal(1, sends);
    }

    [Fact]
    public async Task Refresh_omitting_rotated_token_retains_old_token_and_does_not_use_id_token()
    {
        using var http = Client(request =>
        {
            var form = Query("?" + request.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
            Assert.Equal("refresh_token", form["grant_type"]);
            Assert.Equal("old&refresh", form["refresh_token"]);
            Assert.Equal("secret", form["client_secret"]);
            Assert.Null(request.Headers.Authorization);
            return Reply(
                """{"access_token":"api","id_token":"identity","token_type":"Bearer","expires_in":100}"""
            );
        });
        var tokens = await new VolvoAuthClient(http).RefreshAsync(
            Endpoints,
            "old&refresh",
            Credentials(ClientAuthentication.Post)
        );
        Assert.Equal("old&refresh", tokens.RefreshToken);
        Assert.Equal("api", tokens.AccessToken);
        Assert.Null(tokens.Scopes);
    }

    [Theory]
    [InlineData("""{"error":"invalid_grant","error_description":"SECRET"}""", "invalid_grant")]
    [InlineData("""{"error":"SECRET","error_description":"SECRET"}""", "oauth_failed")]
    [InlineData("<html>SECRET</html>", "invalid_response")]
    public async Task Failures_do_not_expose_provider_bodies(string body, string expected)
    {
        using var http = Client(_ => Reply(body, HttpStatusCode.BadRequest));
        var ex = await Assert.ThrowsAsync<VolvoApiException>(() =>
            new VolvoAuthClient(http).RefreshAsync(
                Endpoints,
                "refresh",
                Credentials(ClientAuthentication.Basic)
            )
        );
        Assert.Equal(expected, ex.ErrorCode);
        Assert.DoesNotContain("SECRET", ex.ToString());
    }

    [Fact]
    public async Task Oversized_response_is_bounded()
    {
        using var http = Client(_ => Reply(new string('x', 65537)));
        var ex = await Assert.ThrowsAsync<VolvoApiException>(() =>
            new VolvoAuthClient(http).DiscoverAsync()
        );
        Assert.Equal("response_too_large", ex.ErrorCode);
    }

    [Theory]
    [InlineData("""{"access_token":"x","token_type":"Bearer","expires_in":"300"}""")]
    [InlineData("""{"access_token":"x","token_type":"Bearer","expires_in":0}""")]
    [InlineData("""{"access_token":"x","token_type":"Bearer","expires_in":-10}""")]
    [InlineData(
        """{"access_token":"x","token_type":"Bearer","expires_in":300,"refresh_expires_in":"invalid"}"""
    )]
    [InlineData("""{"access_token":"x","token_type":"unknown","expires_in":300}""")]
    [InlineData("""[]""")]
    public async Task Invalid_token_shapes_fail_with_sanitized_errors(string json)
    {
        using var http = Client(_ => Reply(json));
        var error = await Assert.ThrowsAsync<VolvoApiException>(() =>
            new VolvoAuthClient(http).RefreshAsync(
                Endpoints,
                "refresh",
                Credentials(ClientAuthentication.Basic)
            )
        );
        Assert.Equal("invalid_token_response", error.ErrorCode);
    }

    [Fact]
    public async Task OAuth_rate_limit_is_not_replayed_and_exposes_retry_after()
    {
        var requests = 0;
        using var http = Client(_ =>
        {
            requests++;
            var response = Reply("""{"error":"slow_down"}""", HttpStatusCode.TooManyRequests);
            response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(
                TimeSpan.FromSeconds(30)
            );
            return response;
        });
        var error = await Assert.ThrowsAsync<VolvoApiException>(() =>
            new VolvoAuthClient(http).RefreshAsync(
                Endpoints,
                "refresh",
                Credentials(ClientAuthentication.Basic)
            )
        );
        Assert.Equal(TimeSpan.FromSeconds(30), error.RetryAfter);
        Assert.Equal(1, requests);
    }

    private static VolvoClientCredentials Credentials(
        ClientAuthentication method,
        string id = "id",
        string secret = "secret"
    ) =>
        new()
        {
            ClientId = id,
            ClientSecret = secret,
            Authentication = method,
        };

    private static OAuthTransaction Begin(VolvoAuthClient auth, string id = "id") =>
        auth.BeginAuthorization(
            Endpoints,
            id,
            new("https://localhost:8443/callback"),
            ["read:approved"]
        );

    private static Dictionary<string, string> Query(string value) =>
        value
            .TrimStart('?')
            .Split('&')
            .Select(p => p.Split('=', 2))
            .ToDictionary(
                p => Uri.UnescapeDataString(p[0].Replace('+', ' ')),
                p => Uri.UnescapeDataString(p[1].Replace('+', ' '))
            );

    private static HttpResponseMessage Reply(
        string json,
        HttpStatusCode status = HttpStatusCode.OK
    ) => new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static HttpClient Client(Func<HttpRequestMessage, HttpResponseMessage> handler) =>
        new(new FakeHandler(handler));

    private sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> handler)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken ct
        ) => Task.FromResult(handler(request));
    }
}
