using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Volvo.Cli.Storage;
using Volvo.Core;
using Volvo.Core.Models;

namespace Volvo.Cli.Auth;

internal sealed record AuthWarning(string Code, string Message);

internal sealed record AuthStatus(
    string State,
    string? KeyProvider = null,
    DateTimeOffset? AccessExpiresAt = null,
    DateTimeOffset? RefreshExpiresAt = null,
    string[]? Scopes = null,
    AuthWarning[]? Warnings = null
);

internal sealed class LocalAuth(
    LocalStore store,
    TimeProvider clock,
    Func<string, string?> environment,
    Func<SavedCredentials, CancellationToken, Task<VolvoTokens>> refresh,
    INativeTokenStore? nativeStore = null
) : IVolvoTokenProvider
{
    private readonly TokenKeys _keys = new(environment, store.DatabasePath, nativeStore);

    // Begin before browser interaction, release the lock, and check this ticket at commit.
    internal async Task<Guid> BeginLoginAsync(CancellationToken ct)
    {
        await using var stateLock = await store.LockAsync(ct);
        await using var db = await store.OpenAsync(ct);
        await RequireNoCleanupAsync(db, ct);
        var state = await StateAsync(db, ct);
        await db.SaveChangesAsync(ct);
        return state.Revision;
    }

    internal async Task<AuthStatus> CommitLoginAsync(
        Guid ticket,
        SavedCredentials credentials,
        CancellationToken ct
    )
    {
        ValidateCredentials(credentials);
        Validate(credentials.Tokens);
        await using var stateLock = await store.LockAsync(ct);
        await using var db = await store.OpenAsync(ct);
        await RequireNoCleanupAsync(db, ct);
        var state = await StateAsync(db, ct);
        if (state.Revision != ticket)
            throw new LoginRequiredException(
                "Local account state changed during authorization. Start login again."
            );
        var entry = await db.Credentials.SingleOrDefaultAsync(ct);
        var (provider, key) = entry is null
            ? _keys.Select()
            : (entry.KeyProvider, _keys.Load(entry.KeyProvider));
        try
        {
            if (entry is not null)
                _ = Decrypt(entry, key);
            var first = entry is null;
            if (entry is null)
            {
                entry = new Credential { Payload = Array.Empty<byte>(), KeyProvider = provider };
                db.Credentials.Add(entry);
            }
            entry.Identity = Guid.NewGuid();
            entry.Payload = TokenCipher.Encrypt(credentials, key);
            entry.RefreshPending = false;
            state.Revision = Guid.NewGuid();
            db.Selections.RemoveRange(await db.Selections.ToListAsync(ct));
            await db.SaveChangesAsync(ct);
            return Describe(entry, credentials.Tokens) with
            {
                Warnings = FirstSaveWarning(first, provider),
            };
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    private static void ValidateCredentials(SavedCredentials credentials)
    {
        if (
            string.IsNullOrWhiteSpace(credentials.ClientId)
            || string.IsNullOrWhiteSpace(credentials.ClientSecret)
            || string.IsNullOrWhiteSpace(credentials.ApiKey)
        )
            throw new LoginRequiredException(
                "Client ID, client secret and VCC API key are required."
            );
    }

    private static AuthWarning[]? FirstSaveWarning(bool firstSave, KeyProvider provider) =>
        firstSave && provider == KeyProvider.File
            ?
            [
                new(
                    "file_key_storage",
                    "The key is protected by user permissions, not an OS vault. Anyone with both the key and database can decrypt saved secrets. Separate directories are not a strong security boundary."
                ),
            ]
            : null;

    internal async Task<AuthStatus> StatusAsync(CancellationToken ct)
    {
        await using var stateLock = await store.LockAsync(ct);
        await using var db = await store.OpenAsync(ct);
        var entry = await db.Credentials.SingleOrDefaultAsync(ct);
        if (entry is null)
            return new(await db.KeyCleanups.AnyAsync(ct) ? "cleanup_required" : "signed_out");
        var key = _keys.Load(entry.KeyProvider);
        try
        {
            return Describe(entry, Decrypt(entry, key).Tokens);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    internal async Task<AuthStatus> LogoutAsync(CancellationToken ct)
    {
        await using var stateLock = await store.LockAsync(ct);
        await using var db = await store.OpenAsync(ct);
        var entry = await db.Credentials.SingleOrDefaultAsync(ct);
        var cleanup = await db.KeyCleanups.SingleOrDefaultAsync(ct);
        if (entry is not null)
        {
            if (entry.KeyProvider != KeyProvider.External && cleanup is null)
            {
                cleanup = new KeyCleanup { KeyProvider = entry.KeyProvider };
                db.KeyCleanups.Add(cleanup);
            }
            db.Credentials.Remove(entry);
        }
        db.Selections.RemoveRange(await db.Selections.ToListAsync(ct));
        (await StateAsync(db, ct)).Revision = Guid.NewGuid();
        // Persist secret removal and retryable cleanup intent atomically, before deleting a key.
        await db.SaveChangesAsync(ct);
        if (cleanup is not null)
        {
            _keys.Delete(cleanup.KeyProvider);
            db.KeyCleanups.Remove(cleanup);
            await db.SaveChangesAsync(ct);
        }
        return new("signed_out");
    }

    public ValueTask<string> GetAccessTokenAsync(CancellationToken cancellationToken = default) =>
        AccessAsync(null, cancellationToken);

    public ValueTask<string> RenewAccessTokenAsync(
        string rejectedAccessToken,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rejectedAccessToken);
        return AccessAsync(rejectedAccessToken, cancellationToken);
    }

    internal async Task<(
        string ApiKey,
        string[]? Scopes,
        Guid Identity
    )> ResourceConfigurationAsync(CancellationToken ct)
    {
        _ = await GetAccessTokenAsync(ct);
        await using var stateLock = await store.LockAsync(ct);
        await using var db = await store.OpenAsync(ct);
        var entry = await db.Credentials.SingleOrDefaultAsync(ct)
            ?? throw new LoginRequiredException("Run volvo auth login first.");
        var key = _keys.Load(entry.KeyProvider);
        try
        {
            var saved = Decrypt(entry, key);
            return (saved.ApiKey, saved.Tokens.Scopes, entry.Identity);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    internal async Task<AuthStatus> RefreshNowAsync(CancellationToken ct)
    {
        _ = await AccessAsync(null, ct, force: true);
        return await StatusAsync(ct);
    }

    internal IVolvoTokenProvider ForAccount(Guid identity) => new AccountTokens(this, identity);

    private sealed class AccountTokens(LocalAuth auth, Guid identity) : IVolvoTokenProvider
    {
        public ValueTask<string> GetAccessTokenAsync(
            CancellationToken cancellationToken = default
        ) => auth.AccessAsync(null, cancellationToken, identity: identity);

        public ValueTask<string> RenewAccessTokenAsync(
            string rejectedAccessToken,
            CancellationToken cancellationToken = default
        ) => auth.AccessAsync(rejectedAccessToken, cancellationToken, identity: identity);
    }

    private async ValueTask<string> AccessAsync(
        string? rejected,
        CancellationToken ct,
        bool force = false,
        Guid? identity = null
    )
    {
        await using var stateLock = await store.LockAsync(ct);
        await using var db = await store.OpenAsync(ct);
        var entry = await db.Credentials.SingleOrDefaultAsync(ct)
            ?? throw new LoginRequiredException(
                "No saved login. Run volvo auth login in an interactive terminal (or use --manual on headless Debian)."
            );
        if (identity is not null && entry.Identity != identity)
            throw new LoginRequiredException("The saved account changed. Retry the command.");
        var key = _keys.Load(entry.KeyProvider);
        try
        {
            var saved = Decrypt(entry, key);
            if (entry.RefreshPending)
                throw new LoginRequiredException(
                    "A previous refresh may have consumed the token. Login again; it will not be replayed."
                );
            var current = saved.Tokens;
            var rejectionStillCurrent =
                rejected is not null
                && string.Equals(rejected, current.AccessToken, StringComparison.Ordinal);
            if (
                !force
                && !rejectionStillCurrent
                && current.AccessExpiresAt > clock.GetUtcNow().AddMinutes(1)
            )
                return current.AccessToken;
            return await RefreshAsync(db, entry, saved, key, ct);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    private async Task<string> RefreshAsync(
        LocalDatabase db,
        Credential entry,
        SavedCredentials saved,
        byte[] key,
        CancellationToken ct
    )
    {
        var old = saved.Tokens;
        if (
            string.IsNullOrWhiteSpace(old.RefreshToken)
            || old.RefreshExpiresAt <= clock.GetUtcNow()
        )
            throw new LoginRequiredException("No usable refresh token remains. Login again.");
        entry.RefreshPending = true;
        await db.SaveChangesAsync(ct);
        // Any failure leaves pending set: even cancellation or a lost response may have consumed the token.
        var received = await refresh(saved, ct);
        Validate(received);
        var merged = new VolvoTokens
        {
            AccessToken = received.AccessToken,
            AccessExpiresAt = received.AccessExpiresAt,
            RefreshToken = received.RefreshToken ?? old.RefreshToken,
            RefreshExpiresAt = received.RefreshExpiresAt ?? old.RefreshExpiresAt,
            Scopes = received.Scopes ?? old.Scopes,
        };
        entry.Payload = TokenCipher.Encrypt(
            new SavedCredentials
            {
                ClientId = saved.ClientId,
                ClientSecret = saved.ClientSecret,
                ApiKey = saved.ApiKey,
                Tokens = merged,
            },
            key
        );
        entry.RefreshPending = false;
        // Rotation must survive caller cancellation after a successful response.
        await db.SaveChangesAsync(CancellationToken.None);
        return merged.AccessToken;
    }

    private void Validate(VolvoTokens tokens)
    {
        if (
            string.IsNullOrWhiteSpace(tokens.AccessToken)
            || tokens.AccessExpiresAt <= clock.GetUtcNow()
            || tokens.RefreshExpiresAt <= clock.GetUtcNow()
        )
            throw new LoginRequiredException("Volvo did not return usable tokens. Login again.");
    }

    private AuthStatus Describe(Credential entry, VolvoTokens tokens)
    {
        var state =
            entry.RefreshPending ? "login_required"
            : tokens.AccessExpiresAt > clock.GetUtcNow().AddMinutes(1) ? "local"
            : string.IsNullOrWhiteSpace(tokens.RefreshToken)
            || tokens.RefreshExpiresAt <= clock.GetUtcNow()
                ? "login_required"
            : "refresh_required";
        return new(
            state,
            entry.KeyProvider.ToString().ToLowerInvariant(),
            tokens.AccessExpiresAt,
            tokens.RefreshExpiresAt,
            tokens.Scopes ?? Array.Empty<string>()
        );
    }

    private static SavedCredentials Decrypt(Credential entry, byte[] key)
    {
        try
        {
            return TokenCipher.Decrypt(entry.Payload, key);
        }
        catch (Exception ex) when (ex is CryptographicException or JsonException)
        {
            throw new LoginRequiredException(
                "Saved secrets could not be unlocked. Restore the original key, or logout and login again."
            );
        }
    }

    private static async Task<AccountState> StateAsync(LocalDatabase db, CancellationToken ct)
    {
        var state = await db.AccountStates.SingleOrDefaultAsync(ct);
        if (state is null)
        {
            state = new AccountState { Revision = Guid.NewGuid() };
            db.AccountStates.Add(state);
        }
        return state;
    }

    private static async Task RequireNoCleanupAsync(LocalDatabase db, CancellationToken ct)
    {
        if (await db.KeyCleanups.AnyAsync(ct))
            throw new LoginRequiredException(
                "Retry volvo auth logout to finish key cleanup before login."
            );
    }
}
