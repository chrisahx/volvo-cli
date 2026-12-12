using Volvo.Core;

namespace Volvo.Cli.Auth;

internal sealed class LoginFlow(
    VolvoAuthClient auth,
    VolvoOAuthSession oauth,
    LocalAuth local,
    Func<string, string?> environment,
    ILoginInteraction interaction,
    ILoginCallbackHost callbackHost,
    bool allowInteraction,
    TimeSpan timeout,
    TimeProvider clock
)
{
    internal async Task<AuthStatus> LoginAsync(bool manual, bool noBrowser, CancellationToken ct)
    {
        if (!allowInteraction || !interaction.IsInteractive)
            throw new AuthFlowException(
                "authorization_required",
                "Initial consent requires an interactive terminal. Run volvo auth login (or auth login --manual on headless Debian) without --json or redirected input/output. Subsequent auth refresh --json is unattended.",
                3
            );
        if (manual && noBrowser)
            throw new AuthFlowException(
                "invalid_arguments",
                "--manual and --no-browser cannot be combined.",
                2
            );
        using var timeoutSource = new CancellationTokenSource(timeout, clock);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(
            ct,
            timeoutSource.Token
        );
        try
        {
            return await AuthorizeAsync(manual, noBrowser, deadline.Token);
        }
        catch (OperationCanceledException)
            when (deadline.IsCancellationRequested && !ct.IsCancellationRequested)
        {
            throw new AuthFlowException(
                "authorization_timeout",
                "Authorization timed out. Start a new volvo auth login; an old code will not be replayed."
            );
        }
    }

    private async Task<AuthStatus> AuthorizeAsync(bool manual, bool noBrowser, CancellationToken ct)
    {
        var config = await LoginConfiguration.ReadAsync(environment, interaction, ct);
        var ticket = await local.BeginLoginAsync(ct);
        var endpoints = await oauth.DiscoverAsync(ct);
        var transaction = auth.BeginAuthorization(
            endpoints,
            config.Client.ClientId,
            new Uri("https://localhost:8443/callback"),
            config.Scopes
        );
        interaction.WriteLine("Requested scopes: " + string.Join(" ", config.Scopes));
        interaction.WriteLine(
            "Volvo rotates refresh tokens. Select Remember me if appropriate; periodic browser reauthentication is still required."
        );
        var callback = manual
            ? await ManualAsync(transaction, ct)
            : await BrowserAsync(transaction, noBrowser, ct);
        var tokens = await oauth.ExchangeAsync(endpoints, transaction, callback, config.Client, ct);
        return await local.CommitLoginAsync(
            ticket,
            new SavedCredentials
            {
                ClientId = config.Client.ClientId,
                ClientSecret = config.Client.ClientSecret,
                ApiKey = config.ApiKey,
                Tokens = tokens,
            },
            ct
        );
    }

    private async Task<Uri> ManualAsync(OAuthTransaction transaction, CancellationToken ct)
    {
        interaction.WriteLine(
            "Open this URL in a trusted browser. After consent, copy the complete callback URL from the address bar even if localhost is unreachable. Treat both URLs as sensitive; do not share them or paste them into chat."
        );
        interaction.WriteLine(transaction.AuthorizationUri.AbsoluteUri);
        var value = await interaction.ReadSecretAsync("Returned callback URL (hidden)", ct);
        if (!Uri.TryCreate(value, UriKind.Absolute, out var callback))
            throw new AuthFlowException(
                "invalid_callback",
                "Enter the complete registered callback URL, not just the code. Start login again."
            );
        transaction.ValidateCallback(callback);
        return callback;
    }

    private async Task<Uri> BrowserAsync(
        OAuthTransaction transaction,
        bool noBrowser,
        CancellationToken ct
    )
    {
        await using var callback = await callbackHost.StartAsync(transaction, ct);
        if (noBrowser)
        {
            interaction.WriteLine(
                "Open this sensitive authorization URL in the trusted browser connected through your SSH localhost tunnel; do not share it:"
            );
            interaction.WriteLine(transaction.AuthorizationUri.AbsoluteUri);
        }
        else
            interaction.OpenBrowser(transaction.AuthorizationUri);
        interaction.WriteLine(
            "Complete consent in your browser. Waiting for the localhost HTTPS callback..."
        );
        return await callback.WaitAsync(ct);
    }
}
