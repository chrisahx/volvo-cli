using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Time.Testing;
using Volvo.Cli;
using Volvo.Cli.Auth;
using Volvo.Core;

namespace Volvo.Tests.Cli;

public sealed class LoginFlowTests
{
    [Fact]
    public async Task Browser_login_starts_listener_before_browser_and_persists_encrypted_login()
    {
        using var h = new Harness();
        var result = await h.RunAsync("auth", "login");
        Assert.Equal(0, result.Exit);
        Assert.True(h.Interaction.BrowserOpened);
        Assert.True(h.Host.Disposed);
        Assert.Equal(1, h.Exchanges);
        Assert.Equal("API-ACCESS", await h.Store.Auth().GetAccessTokenAsync());
        var status = await h.RunAsync("auth", "status", "--json");
        Assert.Equal(0, status.Exit);
        Assert.Equal(
            "local",
            JsonDocument
                .Parse(status.Out)
                .RootElement.GetProperty("data")
                .GetProperty("state")
                .GetString()
        );
        Assert.DoesNotContain("API-ACCESS", result.Out + result.Error + status.Out);
        Assert.DoesNotContain("CLIENT-SECRET-PRIVATE", result.Out + result.Error + status.Out);
    }

    [Fact]
    public async Task Manual_login_uses_hidden_callback_prompt_without_starting_listener_or_browser()
    {
        using var h = new Harness();
        Assert.Equal(0, (await h.RunAsync("auth", "login", "--manual")).Exit);
        Assert.False(h.Host.Started);
        Assert.False(h.Interaction.BrowserOpened);
        Assert.Contains("Returned callback URL (hidden)", h.Interaction.Prompts);
        Assert.Equal("API-ACCESS", await h.Store.Auth().GetAccessTokenAsync());
    }

    [Fact]
    public async Task Tunnel_mode_prints_url_and_keeps_https_callback_without_launching_browser()
    {
        using var h = new Harness();
        Assert.Equal(0, (await h.RunAsync("auth", "login", "--no-browser")).Exit);
        Assert.True(h.Host.Started);
        Assert.True(h.Host.Disposed);
        Assert.False(h.Interaction.BrowserOpened);
        Assert.NotNull(h.Interaction.AuthorizationUri);
    }

    [Fact]
    public async Task Missing_credentials_use_hidden_prompts()
    {
        using var h = new Harness();
        h.Store.Environment.Remove("VOLVO_CLIENT_ID");
        h.Store.Environment.Remove("VOLVO_CLIENT_SECRET");
        h.Store.Environment.Remove("VOLVO_API_KEY");
        Assert.Equal(0, (await h.RunAsync("auth", "login")).Exit);
        Assert.Contains("Volvo client ID", h.Interaction.Prompts);
        Assert.Contains("Volvo client secret", h.Interaction.Prompts);
        Assert.Contains("VCC API key", h.Interaction.Prompts);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Json_or_redirected_mode_never_prompts_launches_browser_or_sends_http(
        bool json
    )
    {
        using var h = new Harness();
        h.Interaction.IsInteractive = json;
        var args = json ? new[] { "auth", "login", "--manual", "--json" } : ["auth", "login"];
        var result = await h.RunAsync(args);
        Assert.Equal(3, result.Exit);
        Assert.Equal(0, h.Requests);
        Assert.Empty(h.Interaction.Prompts);
        Assert.False(h.Host.Started);
        Assert.False(h.Interaction.BrowserOpened);
        Assert.False(File.Exists(h.Store.Store.DatabasePath));
        if (json)
        {
            Assert.Contains("authorization_required", result.Out);
            Assert.Equal("", result.Error);
        }
    }

    public static IEnumerable<object?[]> ScopeRequests()
    {
        string?[] legacyValues =
        [
            null,
            "",
            "   ",
            "openid conve:vehicle_relation",
            "energy:state:read",
            "openid openid location:read",
            "openid conve:lock conve:engine_start_stop offline_access unknown",
        ];
        foreach (var mode in new[] { "browser", "--manual", "--no-browser" })
        foreach (var value in legacyValues)
            yield return [mode, value];
    }

    [Theory]
    [MemberData(nameof(ScopeRequests))]
    public async Task Every_login_mode_requests_exact_approved_scopes_ignoring_legacy_environment(
        string mode,
        string? legacyValue
    )
    {
        using var h = new Harness();
        if (legacyValue is not null)
            h.Store.Environment["VOLVO_SCOPES"] = legacyValue;
        var args = mode == "browser" ? new[] { "auth", "login" } : ["auth", "login", mode];
        Assert.Equal(0, (await h.RunAsync(args)).Exit);
        var scope = Query(h.Interaction.AuthorizationUri!.Query)["scope"];
        const string expected =
            "openid conve:battery_charge_level conve:brake_status conve:command_accessibility conve:commands "
            + "conve:diagnostics_engine_status conve:diagnostics_workshop conve:doors_status conve:engine_status "
            + "conve:fuel_status conve:lock_status conve:odometer_status conve:trip_statistics conve:tyre_status "
            + "conve:vehicle_relation conve:warnings conve:windows_status energy:capability:read energy:state:read location:read";
        Assert.Equal(expected, scope);
        Assert.Equal(20, scope.Split(' ').Distinct(StringComparer.Ordinal).Count());
        Assert.DoesNotContain("offline_access", scope);
    }

    [Theory]
    [InlineData("openid conve:vehicle_relation")]
    [InlineData(null)]
    public async Task Login_persists_and_reports_only_returned_scopes(string? grantedScopes)
    {
        using var h = new Harness();
        h.GrantedScopes = grantedScopes;
        Assert.Equal(0, (await h.RunAsync("auth", "login")).Exit);
        var saved = await h.Store.Auth().ResourceConfigurationAsync(default);
        Assert.Equal(grantedScopes?.Split(' '), saved.Scopes);
        var status = await h.RunAsync("auth", "status", "--json");
        using var json = JsonDocument.Parse(status.Out);
        var scopes = json.RootElement.GetProperty("data").GetProperty("scopes");
        Assert.Equal(
            grantedScopes?.Split(' ') ?? [],
            scopes.EnumerateArray().Select(s => s.GetString())
        );
    }

    [Theory]
    [InlineData("denied", 3)]
    [InlineData("wrong_state", 1)]
    [InlineData("duplicate", 1)]
    [InlineData("wrong_destination", 1)]
    public async Task Invalid_manual_callbacks_or_denial_do_not_exchange_or_save_tokens(
        string mode,
        int exit
    )
    {
        using var h = new Harness();
        h.Interaction.CallbackMode = mode;
        Assert.Equal(exit, (await h.RunAsync("auth", "login", "--manual")).Exit);
        Assert.Equal(0, h.Exchanges);
        Assert.Equal("signed_out", (await h.Store.Auth().StatusAsync(default)).State);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Timeout_and_caller_cancellation_close_listener_without_exchange(bool timeout)
    {
        using var h = new Harness();
        var clock = new FakeTimeProvider(h.Store.Clock.GetUtcNow());
        h.Clock = clock;
        h.Host.Block = true;
        using var cts = new CancellationTokenSource();
        var pending = h.RunWithCancellationAsync(["auth", "login"], cts.Token);
        try
        {
            // Cancel only after the listener is waiting, not during cold SQLite startup.
            await h.Host.Waiting.Task.WaitAsync(TimeSpan.FromSeconds(10));
            if (timeout)
                clock.Advance(h.Timeout);
            else
                cts.Cancel();
            var result = await pending.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal(1, result.Exit);
            Assert.Contains(timeout ? "timed out" : "cancelled", result.Error);
            Assert.True(h.Host.Disposed);
            Assert.Equal(0, h.Exchanges);
            Assert.Equal("signed_out", (await h.Store.Auth().StatusAsync(default)).State);
        }
        finally
        {
            cts.Cancel();
            await pending;
        }
    }

    [Fact]
    public async Task Cancellation_before_start_does_not_create_listener_or_exchange_tokens()
    {
        using var h = new Harness();
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var result = await h.RunWithCancellationAsync(["auth", "login"], cts.Token);
        Assert.Equal(1, result.Exit);
        Assert.Contains("cancelled", result.Error);
        Assert.False(h.Host.Started);
        Assert.False(h.Host.Disposed);
        Assert.Equal(0, h.Exchanges);
    }

    [Fact]
    public async Task Browser_or_tls_startup_failure_has_clear_error_and_does_not_exchange()
    {
        using var h = new Harness();
        h.Interaction.BrowserFails = true;
        Assert.Equal(1, (await h.RunAsync("auth", "login")).Exit);
        Assert.True(h.Host.Disposed);
        Assert.Equal(0, h.Exchanges);
        h.Interaction.BrowserFails = false;
        h.Host.StartFails = true;
        var result = await h.RunAsync("auth", "login");
        Assert.Equal(1, result.Exit);
        Assert.Contains("Test certificate unavailable", result.Error);
        Assert.Equal(0, h.Exchanges);
    }

    [Fact]
    public async Task Logout_during_consent_prevents_login_commit()
    {
        using var h = new Harness();
        h.BeforeExchangeReply = async () =>
        {
            await h.Store.Auth().LogoutAsync(default);
        };
        Assert.Equal(3, (await h.RunAsync("auth", "login")).Exit);
        Assert.Equal(1, h.Exchanges);
        Assert.Equal("signed_out", (await h.Store.Auth().StatusAsync(default)).State);
    }

    [Fact]
    public async Task Explicit_refresh_is_unattended_even_with_current_access_and_saves_rotation()
    {
        using var h = new Harness();
        await h.Store.SaveAsync();
        var result = await h.RunAsync("auth", "refresh", "--json");
        Assert.Equal(0, result.Exit);
        Assert.Equal(1, h.Refreshes);
        Assert.Equal("API-ACCESS", await h.Store.Auth().GetAccessTokenAsync());
        Assert.Empty(h.Interaction.Prompts);
        Assert.False(h.Host.Started);
        Assert.DoesNotContain("API-ACCESS", result.Out);
        Assert.DoesNotContain("ROTATED-REFRESH", result.Out);
        Assert.Equal("", result.Error);
        using var json = JsonDocument.Parse(result.Out);
        Assert.Equal(
            "local",
            json.RootElement.GetProperty("data").GetProperty("state").GetString()
        );
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Failed_refresh_never_replays_even_after_restart(bool invalidGrant)
    {
        using var h = new Harness();
        await h.Store.SaveAsync();
        h.FailRefresh = invalidGrant ? "invalid_grant" : "lost_response";
        var first = await h.RunAsync("auth", "refresh", "--json");
        Assert.Equal(invalidGrant ? 3 : 1, first.Exit);
        var second = await h.RunAsync("auth", "refresh", "--json");
        Assert.Equal(3, second.Exit);
        Assert.Equal(1, h.Refreshes);
        Assert.Contains("login_required", second.Out);
        Assert.DoesNotContain("SECRET", first.Out + second.Out);
    }

    [Fact]
    public async Task Mutually_exclusive_login_modes_are_argument_errors()
    {
        using var h = new Harness();
        Assert.Equal(2, (await h.RunAsync("auth", "login", "--manual", "--no-browser")).Exit);
        Assert.Equal(0, h.Requests);
    }

    [Fact]
    public async Task File_key_warning_is_visible_once_in_human_login_output()
    {
        using var h = new Harness();
        h.Store.Native.Unavailable = true;
        var first = await h.RunAsync("auth", "login", "--manual");
        Assert.Equal(0, first.Exit);
        Assert.Contains("file_key_storage", first.Error);
        var second = await h.RunAsync("auth", "login", "--manual");
        Assert.Equal(0, second.Exit);
        Assert.DoesNotContain("file_key_storage", second.Error);
    }

    private static Dictionary<string, string> Query(string value) =>
        value
            .TrimStart('?')
            .Split('&')
            .Select(p => p.Split('=', 2))
            .ToDictionary(
                p => Uri.UnescapeDataString(p[0].Replace('+', ' ')),
                p => Uri.UnescapeDataString(p[1].Replace('+', ' '))
            );

    private sealed class Harness : IDisposable
    {
        internal TestStore Store { get; } = new();
        internal Interaction Interaction { get; } = new();
        internal Host Host { get; }
        private readonly HttpClient _http;
        internal int Requests { get; private set; }
        internal int Exchanges { get; private set; }
        internal int Refreshes { get; private set; }
        internal string? FailRefresh { get; set; }
        internal string? GrantedScopes { get; set; } = "openid conve:vehicle_relation";
        internal Func<Task>? BeforeExchangeReply { get; set; }
        internal TimeSpan Timeout { get; set; } = TimeSpan.FromMinutes(5);
        internal TimeProvider? Clock { get; set; }

        internal Harness()
        {
            Host = new Host(Interaction);
            Interaction.Host = Host;
            Store.Environment["VOLVO_CLIENT_ID"] = "client-id-private";
            Store.Environment["VOLVO_CLIENT_SECRET"] = "CLIENT-SECRET-PRIVATE";
            Store.Environment["VOLVO_API_KEY"] = "API-KEY-PRIVATE";
            _http = new HttpClient(new Handler(HandleAsync));
        }

        private async Task<HttpResponseMessage> HandleAsync(
            HttpRequestMessage request,
            CancellationToken ct
        )
        {
            Requests++;
            Assert.Equal("auth.volvocars.com", request.RequestUri!.Host);
            Assert.False(request.Headers.Contains("vcc-api-key"));
            if (request.Method == HttpMethod.Get)
            {
                Assert.Null(request.Headers.Authorization);
                return Reply(
                    $$"""
                    {"issuer":"{{VolvoAuthClient.ExpectedIssuer}}",
                    "authorization_endpoint":"{{VolvoAuthClient.ExpectedIssuer}}/protocol/openid-connect/auth",
                    "token_endpoint":"{{VolvoAuthClient.ExpectedIssuer}}/protocol/openid-connect/token",
                    "code_challenge_methods_supported":["S256"]}
                    """
                );
            }
            Assert.Equal("Basic", request.Headers.Authorization!.Scheme);
            Assert.Equal(
                "client-id-private:CLIENT-SECRET-PRIVATE",
                Encoding.UTF8.GetString(
                    Convert.FromBase64String(request.Headers.Authorization.Parameter!)
                )
            );
            var body = await request.Content!.ReadAsStringAsync(ct);
            Assert.DoesNotContain("API-KEY-PRIVATE", body);
            var form = Query("?" + body);
            if (form["grant_type"] == "authorization_code")
            {
                Exchanges++;
                Assert.Equal("https://localhost:8443/callback", form["redirect_uri"]);
                Assert.True(form.ContainsKey("code_verifier"));
                if (BeforeExchangeReply is not null)
                    await BeforeExchangeReply();
            }
            else
            {
                Refreshes++;
                Assert.False(form.ContainsKey("code_verifier"));
                Assert.False(form.ContainsKey("scope"));
                if (FailRefresh == "lost_response")
                    throw new HttpRequestException("SECRET untrusted network error");
                if (FailRefresh is not null)
                    return Reply(
                        """{"error":"invalid_grant","error_description":"SECRET"}""",
                        HttpStatusCode.BadRequest
                    );
            }
            var tokens = new Dictionary<string, object>
            {
                ["access_token"] = "API-ACCESS",
                ["refresh_token"] = "ROTATED-REFRESH",
                ["token_type"] = "Bearer",
                ["expires_in"] = 300,
            };
            if (GrantedScopes is not null)
                tokens["scope"] = GrantedScopes;
            return Reply(JsonSerializer.Serialize(tokens));
        }

        internal Task<(int Exit, string Out, string Error)> RunAsync(params string[] args) =>
            RunWithCancellationAsync(args, default);

        internal async Task<(int Exit, string Out, string Error)> RunWithCancellationAsync(
            string[] args,
            CancellationToken ct
        )
        {
            using var stdout = new StringWriter();
            using var stderr = new StringWriter();
            var runtime = new AuthRuntime(_http, Interaction, Host)
            {
                Clock = Clock ?? Store.Clock,
                LoginTimeout = Timeout,
            };
            var exit = await CliApplication.RunAsync(
                args,
                Store.Get,
                stdout,
                stderr,
                ct,
                Store.Native,
                runtime
            );
            return (exit, stdout.ToString(), stderr.ToString());
        }

        public void Dispose()
        {
            _http.Dispose();
            Store.Dispose();
        }

        private static HttpResponseMessage Reply(
            string value,
            HttpStatusCode status = HttpStatusCode.OK
        ) => new(status) { Content = new StringContent(value, Encoding.UTF8, "application/json") };
    }

    private sealed class Handler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send
    ) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken ct
        ) => send(request, ct);
    }

    private sealed class Interaction : ILoginInteraction
    {
        public bool IsInteractive { get; set; } = true;
        internal List<string> Prompts { get; } = [];
        internal Uri? AuthorizationUri { get; private set; }
        internal Host? Host { get; set; }
        internal bool BrowserOpened { get; private set; }
        internal bool BrowserFails { get; set; }
        internal string CallbackMode { get; set; } = "valid";

        public ValueTask<string> ReadSecretAsync(string prompt, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            Prompts.Add(prompt);
            return ValueTask.FromResult(
                prompt switch
                {
                    "Volvo client ID" => "client-id-private",
                    "Volvo client secret" => "CLIENT-SECRET-PRIVATE",
                    "VCC API key" => "API-KEY-PRIVATE",
                    "Returned callback URL (hidden)" => Callback(AuthorizationUri!).AbsoluteUri,
                    _ => throw new InvalidOperationException("Unexpected prompt"),
                }
            );
        }

        internal Uri Callback(Uri authorization)
        {
            var state = Query(authorization.Query)["state"];
            return CallbackMode switch
            {
                "denied" => new(
                    "https://localhost:8443/callback?state=" + state + "&error=access_denied"
                ),
                "wrong_state" => new("https://localhost:8443/callback?state=wrong&code=AUTH-CODE"),
                "duplicate" => new(
                    "https://localhost:8443/callback?state=" + state + "&code=AUTH-CODE&code=other"
                ),
                "wrong_destination" => new(
                    "https://evil.example/callback?state=" + state + "&code=AUTH-CODE"
                ),
                _ => new("https://localhost:8443/callback?state=" + state + "&code=AUTH-CODE"),
            };
        }

        public void WriteLine(string text)
        {
            if (text.StartsWith(VolvoAuthClient.ExpectedIssuer, StringComparison.Ordinal))
                AuthorizationUri = new(text);
        }

        public void OpenBrowser(Uri uri)
        {
            Assert.True(Host!.Started);
            if (BrowserFails)
                throw new AuthFlowException("browser_unavailable", "Test browser unavailable");
            BrowserOpened = true;
            AuthorizationUri = uri;
        }
    }

    private sealed class Host(Interaction interaction) : ILoginCallbackHost
    {
        internal bool Started { get; private set; }
        internal bool Disposed { get; set; }
        internal bool Block { get; set; }
        internal bool StartFails { get; set; }
        internal TaskCompletionSource Waiting { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<ICallbackReceiver> StartAsync(
            OAuthTransaction transaction,
            CancellationToken ct
        )
        {
            if (StartFails)
                throw new AuthFlowException(
                    "callback_certificate_invalid",
                    "Test certificate unavailable"
                );
            Started = true;
            Disposed = false;
            return Task.FromResult<ICallbackReceiver>(new Receiver(this, transaction, interaction));
        }

        private sealed class Receiver(
            Host host,
            OAuthTransaction transaction,
            Interaction interaction
        ) : ICallbackReceiver
        {
            public async Task<Uri> WaitAsync(CancellationToken ct)
            {
                if (host.Block)
                {
                    host.Waiting.TrySetResult();
                    await Task.Delay(Timeout.InfiniteTimeSpan, ct);
                }
                return interaction.Callback(transaction.AuthorizationUri);
            }

            public ValueTask DisposeAsync()
            {
                host.Disposed = true;
                return ValueTask.CompletedTask;
            }
        }
    }
}
