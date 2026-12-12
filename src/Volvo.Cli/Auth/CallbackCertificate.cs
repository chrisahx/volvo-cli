using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Volvo.Cli.Auth;

internal static class CallbackCertificate
{
    internal static async Task<X509Certificate2> LoadAsync(
        Func<string, string?> environment,
        ILoginInteraction interaction,
        CancellationToken ct
    )
    {
        X509Certificate2? certificate = null;
        try
        {
            certificate = environment("VOLVO_CALLBACK_CERTIFICATE") is { } path
                ? await LoadFileAsync(path, environment, interaction, ct)
                : LoadDevelopmentCertificate();
            Validate(certificate, TimeProvider.System);
            return certificate;
        }
        catch (CryptographicException)
        {
            certificate?.Dispose();
            throw Unavailable();
        }
        catch
        {
            certificate?.Dispose();
            throw;
        }
    }

    private static X509Certificate2 LoadDevelopmentCertificate()
    {
        using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser);
        store.Open(OpenFlags.ReadOnly);
        var certificates = store.Certificates.Cast<X509Certificate2>().ToArray();
        var certificate = certificates
            .Where(IsDevelopmentCertificate)
            .OrderByDescending(c => c.NotAfter)
            .FirstOrDefault()!;
        foreach (var other in certificates)
            if (!ReferenceEquals(other, certificate))
                other.Dispose();
        if (certificate is null)
            throw Unavailable();
        return certificate;
    }

    private static void ValidateFilePath(string path)
    {
        if (!Path.IsPathFullyQualified(path))
            throw new IOException();
        FileTokenKey.RejectAncestorLinks(path);
        FileTokenKey.ValidatePath(Path.GetDirectoryName(path)!, directory: true);
        FileTokenKey.ValidatePath(path, directory: false);
    }

    private static async Task<X509Certificate2> LoadFileAsync(
        string path,
        Func<string, string?> environment,
        ILoginInteraction interaction,
        CancellationToken ct
    )
    {
        try
        {
            ValidateFilePath(path);
            var password = environment("VOLVO_CALLBACK_CERTIFICATE_PASSWORD")
                ?? await interaction.ReadSecretAsync("Callback PFX password (empty if none)", ct);
            // Schannel cannot serve TLS with ephemeral PFX keys. macOS also needs
            // the platform default key storage; Linux supports ephemeral keys.
            var flags = OperatingSystem.IsLinux()
                ? X509KeyStorageFlags.EphemeralKeySet
                : X509KeyStorageFlags.DefaultKeySet;
            return X509CertificateLoader.LoadPkcs12FromFile(path, password, flags);
        }
        catch (Exception ex)
            when (ex is IOException or UnauthorizedAccessException or CryptographicException)
        {
            throw new AuthFlowException(
                "callback_certificate_invalid",
                "Could not load a private callback PFX. Check its absolute path, private parent directory, ownership/private permissions and password. See docs/authentication.md."
            );
        }
    }

    internal static void Validate(
        X509Certificate2 certificate,
        TimeProvider clock,
        Func<X509Certificate2, bool>? trust = null
    )
    {
        var now = clock.GetUtcNow();
        if (
            !certificate.HasPrivateKey
            || certificate.NotBefore.ToUniversalTime() > now.UtcDateTime
            || certificate.NotAfter.ToUniversalTime() <= now.UtcDateTime
        )
            throw Unavailable();
        if (
            !certificate.MatchesHostname("localhost", allowWildcards: false, allowCommonName: false)
            || !AllowsServerAuthentication(certificate)
        )
            throw Unavailable();
        if (!(trust ?? IsTrusted)(certificate))
            throw new AuthFlowException(
                "callback_certificate_untrusted",
                "The localhost HTTPS certificate is not trusted by the local OS. Trust it in the OS and browser before login; see docs/authentication.md. TLS verification will not be disabled."
            );
    }

    private static bool IsDevelopmentCertificate(X509Certificate2 certificate) =>
        certificate.HasPrivateKey
        && certificate.NotAfter.ToUniversalTime() > DateTime.UtcNow
        && certificate.Extensions.Any(e => e.Oid?.Value == "1.3.6.1.4.1.311.84.1.1");

    private static bool AllowsServerAuthentication(X509Certificate2 certificate) =>
        certificate
            .Extensions.OfType<X509EnhancedKeyUsageExtension>()
            .Any(e => e.EnhancedKeyUsages.Cast<Oid>().Any(oid => oid.Value == "1.3.6.1.5.5.7.3.1"));

    private static bool IsTrusted(X509Certificate2 certificate)
    {
        using var chain = new X509Chain();
        chain.ChainPolicy.DisableCertificateDownloads = true;
        chain.ChainPolicy.ApplicationPolicy.Add(new Oid("1.3.6.1.5.5.7.3.1"));
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck; // Local development certificates have no revocation service.
        return chain.Build(certificate);
    }

    private static AuthFlowException Unavailable() =>
        new(
            "callback_certificate_invalid",
            "A valid, trusted localhost server certificate with a protected private key is required. Run dotnet dev-certs https --trust on the desktop, or configure VOLVO_CALLBACK_CERTIFICATE; see docs/authentication.md. Manual login does not need a local listener certificate."
        );
}
