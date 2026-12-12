using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Volvo.Cli.Auth;
using Volvo.Cli.Storage;
using Volvo.Core;

namespace Volvo.Tests.Cli;

[CollectionDefinition("HTTPS callback", DisableParallelization = true)]
public sealed class CallbackCollection;

[Collection("HTTPS callback")]
public sealed class CallbackTests
{
    [Fact]
    public async Task Real_https_listener_validates_requests_and_accepts_exactly_one_callback()
    {
        using var certificate = Certificate();
        using var http = Client(certificate);
        var transaction = Transaction();
        await using var receiver = await LoopbackCallback.StartAsync(
            transaction,
            certificate,
            default
        );
        Assert.All(receiver.Addresses, address => Assert.True(new Uri(address).IsLoopback));
        var valid = Callback(transaction);
        foreach (
            var url in new[]
            {
                "https://localhost:8443/other" + valid.Query,
                "https://localhost:8443/callback?state=wrong&code=AUTH-CODE",
                valid.AbsoluteUri + "&code=other",
            }
        )
        {
            using var invalid = await http.GetAsync(url);
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        }
        using (var request = new HttpRequestMessage(HttpMethod.Get, valid))
        {
            request.Headers.Host = "attacker.example:8443";
            using var invalidHost = await http.SendAsync(request);
            Assert.Equal(HttpStatusCode.BadRequest, invalidHost.StatusCode);
        }
        using (var posted = await http.PostAsync(valid, null))
            Assert.Equal(HttpStatusCode.BadRequest, posted.StatusCode);
        using var accepted = await http.GetAsync(valid);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        Assert.True(accepted.Headers.CacheControl!.NoStore);
        Assert.Equal("no-referrer", Assert.Single(accepted.Headers.GetValues("Referrer-Policy")));
        Assert.Equal(
            "nosniff",
            Assert.Single(accepted.Headers.GetValues("X-Content-Type-Options"))
        );
        var body = await accepted.Content.ReadAsStringAsync();
        Assert.DoesNotContain("AUTH-CODE", body);
        Assert.DoesNotContain("http", body);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        Assert.Equal(valid, await receiver.WaitAsync(timeout.Token));
        using var duplicate = await http.GetAsync(valid);
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
    }

    [Fact]
    public async Task Denied_consent_callback_is_delivered_without_reflecting_provider_error()
    {
        using var certificate = Certificate();
        using var http = Client(certificate);
        var transaction = Transaction();
        await using var receiver = await LoopbackCallback.StartAsync(
            transaction,
            certificate,
            default
        );
        var denied = new Uri(
            "https://localhost:8443/callback?state="
                + State(transaction)
                + "&error=access_denied&error_description=SECRET"
        );
        using var response = await http.GetAsync(denied);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain("SECRET", await response.Content.ReadAsStringAsync());
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        Assert.Equal(denied, await receiver.WaitAsync(timeout.Token));
    }

    [Fact]
    public async Task Cancellation_disposes_server_and_releases_port()
    {
        var receiver = await LoopbackCallback.StartAsync(Transaction(), Certificate(), default);
        using var timeout = new CancellationTokenSource(30);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            receiver.WaitAsync(timeout.Token)
        );
        await receiver.DisposeAsync();
        await receiver.DisposeAsync();
        using var port = new TcpListener(IPAddress.Loopback, 8443);
        port.Start();
    }

    [Fact]
    public async Task Occupied_port_fails_with_actionable_sanitized_error()
    {
        using var port = new TcpListener(IPAddress.Loopback, 8443);
        port.Start();
        var error = await Assert.ThrowsAsync<AuthFlowException>(() =>
            LoopbackCallback.StartAsync(Transaction(), Certificate(), default)
        );
        Assert.Equal("callback_listener_unavailable", error.Code);
        Assert.Contains("localhost:8443", error.Message);
    }

    [Fact]
    public async Task External_kestrel_configuration_cannot_add_public_listeners()
    {
        const string variable = "Kestrel__Endpoints__Unwanted__Url";
        var old = Environment.GetEnvironmentVariable(variable);
        Environment.SetEnvironmentVariable(variable, "http://0.0.0.0:0");
        try
        {
            await using var receiver = await LoopbackCallback.StartAsync(
                Transaction(),
                Certificate(),
                default
            );
            Assert.NotEmpty(receiver.Addresses);
            Assert.All(receiver.Addresses, address =>
            {
                var uri = new Uri(address);
                Assert.Equal("https", uri.Scheme);
                Assert.Equal(8443, uri.Port);
                Assert.True(uri.IsLoopback);
            });
        }
        finally
        {
            Environment.SetEnvironmentVariable(variable, old);
        }
    }

    [Fact]
    public void Certificate_requires_private_key_localhost_san_server_usage_validity_and_trust()
    {
        using var good = Certificate();
        CallbackCertificate.Validate(good, TimeProvider.System, _ => true);
        Assert.Equal(
            "callback_certificate_untrusted",
            Assert
                .Throws<AuthFlowException>(() =>
                    CallbackCertificate.Validate(good, TimeProvider.System)
                )
                .Code
        );
        Assert.Equal(
            "callback_certificate_untrusted",
            Assert
                .Throws<AuthFlowException>(() =>
                    CallbackCertificate.Validate(good, TimeProvider.System, _ => false)
                )
                .Code
        );
        using var publicOnly = X509CertificateLoader.LoadCertificate(
            good.Export(X509ContentType.Cert)
        );
        Assert.Throws<AuthFlowException>(() =>
            CallbackCertificate.Validate(publicOnly, TimeProvider.System, _ => true)
        );
        using var wrongHost = Certificate("wrong.example");
        Assert.Throws<AuthFlowException>(() =>
            CallbackCertificate.Validate(wrongHost, TimeProvider.System, _ => true)
        );
        using var expired = Certificate(expired: true);
        Assert.Throws<AuthFlowException>(() =>
            CallbackCertificate.Validate(expired, TimeProvider.System, _ => true)
        );
        using var wrongUsage = Certificate(serverUsage: false);
        Assert.Throws<AuthFlowException>(() =>
            CallbackCertificate.Validate(wrongUsage, TimeProvider.System, _ => true)
        );
    }

    [Fact]
    public async Task Invalid_certificate_paths_passwords_and_permissions_fail_without_fallback()
    {
        using var f = new TestStore();
        var interaction = new NoPrompt();
        f.Environment["VOLVO_CALLBACK_CERTIFICATE"] = "relative.pfx";
        Assert.Equal(
            "callback_certificate_invalid",
            (
                await Assert.ThrowsAsync<AuthFlowException>(() =>
                    CallbackCertificate.LoadAsync(f.Get, interaction, default)
                )
            ).Code
        );
        var path = Path.Combine(f.Root, "callback.pfx");
        using (var certificate = Certificate())
        using (var file = PrivateFiles.Open(path, FileShare.None))
            file.Write(certificate.Export(X509ContentType.Pkcs12, "correct-password"));
        f.Environment["VOLVO_CALLBACK_CERTIFICATE"] = path;
        f.Environment["VOLVO_CALLBACK_CERTIFICATE_PASSWORD"] = "wrong-password";
        var passwordError = await Assert.ThrowsAsync<AuthFlowException>(() =>
            CallbackCertificate.LoadAsync(f.Get, interaction, default)
        );
        Assert.Equal("callback_certificate_invalid", passwordError.Code);
        Assert.DoesNotContain("wrong-password", passwordError.ToString());
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(
                path,
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.OtherRead
            );
            await Assert.ThrowsAsync<AuthFlowException>(() =>
                CallbackCertificate.LoadAsync(f.Get, interaction, default)
            );
        }
    }

    private static OAuthTransaction Transaction()
    {
        using var http = new HttpClient();
        return new VolvoAuthClient(http).BeginAuthorization(
            new OAuthEndpoints(
                new(VolvoAuthClient.ExpectedIssuer + "/protocol/openid-connect/auth"),
                new(VolvoAuthClient.ExpectedIssuer + "/protocol/openid-connect/token")
            ),
            "offline-id",
            new("https://localhost:8443/callback"),
            ["openid"]
        );
    }

    private static string State(OAuthTransaction transaction) =>
        transaction
            .AuthorizationUri.Query.TrimStart('?')
            .Split('&')
            .Single(p => p.StartsWith("state=", StringComparison.Ordinal))[6..];

    private static Uri Callback(OAuthTransaction transaction) =>
        new("https://localhost:8443/callback?state=" + State(transaction) + "&code=AUTH-CODE");

    private static X509Certificate2 Certificate(
        string host = "localhost",
        bool expired = false,
        bool serverUsage = true
    )
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest(
            "CN=" + host,
            rsa,
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1
        );
        var san = new SubjectAlternativeNameBuilder();
        san.AddDnsName(host);
        request.CertificateExtensions.Add(san.Build());
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(
            new X509EnhancedKeyUsageExtension(
                new OidCollection { new(serverUsage ? "1.3.6.1.5.5.7.3.1" : "1.3.6.1.5.5.7.3.2") },
                true
            )
        );
        var now = DateTimeOffset.UtcNow;
        using var generated = request.CreateSelfSigned(
            now.AddHours(-2),
            expired ? now.AddHours(-1) : now.AddDays(1)
        );
        // Schannel needs a persisted key; CreateSelfSigned produces an ephemeral key.
        // A PFX round trip gives Windows a usable key container, deleted on disposal.
        // Keep the test key exportable for tests that write a password-protected PFX.
        return X509CertificateLoader.LoadPkcs12(
            generated.Export(X509ContentType.Pkcs12),
            null,
            X509KeyStorageFlags.DefaultKeySet | X509KeyStorageFlags.Exportable
        );
    }

    private static HttpClient Client(X509Certificate2 certificate)
    {
        // Test-only trust of this generated localhost certificate, never a TLS validation bypass.
        var handler = new HttpClientHandler
        {
            AllowAutoRedirect = false,
            ServerCertificateCustomValidationCallback = (_, peer, _, _) =>
            {
                // The expected TLS identity remains localhost when testing a deliberately invalid HTTP Host header.
                if (
                    peer is null
                    || !peer.MatchesHostname(
                        "localhost",
                        allowWildcards: false,
                        allowCommonName: false
                    )
                )
                    return false;
                using var chain = new X509Chain();
                chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
                chain.ChainPolicy.CustomTrustStore.Add(certificate);
                chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
                return chain.Build(peer);
            },
        };
        return new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(10) };
    }

    private sealed class NoPrompt : ILoginInteraction
    {
        public bool IsInteractive => true;

        public ValueTask<string> ReadSecretAsync(string prompt, CancellationToken ct) =>
            throw new InvalidOperationException("Unexpected prompt");

        public void WriteLine(string text) => throw new InvalidOperationException();

        public void OpenBrowser(Uri uri) => throw new InvalidOperationException();
    }
}
