using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Volvo.Cli.Auth;
using Volvo.Cli.Storage;

namespace Volvo.Tests.Cli;

public sealed class StorageTests
{
    [Fact]
    public async Task Real_migrated_store_encrypts_all_secrets_and_survives_restart()
    {
        using var f = new TestStore();
        await f.SaveAsync();
        Assert.Equal(1, f.Native.Writes);
        var auth = f.Auth();
        Assert.Equal("ACCESS-PRIVATE", await auth.GetAccessTokenAsync());
        var status = await auth.StatusAsync(default);
        Assert.Equal("native", status.KeyProvider);
        Assert.Equal("local", status.State);
        var bytes = Encoding.UTF8.GetString(await File.ReadAllBytesAsync(f.Store.DatabasePath));
        foreach (
            var secret in new[]
            {
                "ACCESS-PRIVATE",
                "REFRESH-PRIVATE",
                "CLIENT-SECRET-PRIVATE",
                "API-KEY-PRIVATE",
                "client-id-private",
                "read:approved",
            }
        )
        {
            Assert.DoesNotContain(secret, bytes);
            if (secret != "read:approved")
                Assert.DoesNotContain(secret, JsonSerializer.Serialize(status));
        }
        await using var stateLock = await f.Store.LockAsync(default);
        await using var db = await f.Store.OpenAsync(default);
        Assert.Single(await db.Database.GetAppliedMigrationsAsync());
    }

    [Fact]
    public async Task Unavailable_native_falls_back_to_private_file_and_warns_only_at_first_save()
    {
        using var f = new TestStore();
        f.Native.Unavailable = true;
        var auth = f.Auth();
        var status = await auth.CommitLoginAsync(
            await auth.BeginLoginAsync(default),
            f.Credentials(),
            default
        );
        Assert.Equal("file", status.KeyProvider);
        Assert.Equal("file_key_storage", Assert.Single(status.Warnings!).Code);
        var file = new FileTokenKey(f.Get, f.Store.DatabasePath);
        Assert.True(file.Exists);
        if (!OperatingSystem.IsWindows())
            Assert.Equal(
                UnixFileMode.UserRead | UnixFileMode.UserWrite,
                File.GetUnixFileMode(file.PathName)
            );
        f.Native.Unavailable = false;
        Assert.Equal("file", (await f.Auth().StatusAsync(default)).KeyProvider);
        var second = await auth.CommitLoginAsync(
            await auth.BeginLoginAsync(default),
            f.Credentials(),
            default
        );
        Assert.Null(second.Warnings);
        await auth.LogoutAsync(default);
        Assert.False(file.Exists);
    }

    [Theory]
    [InlineData("not base64")]
    [InlineData("")]
    [InlineData("YQ==")]
    public async Task Invalid_explicit_key_never_falls_back(string value)
    {
        using var f = new TestStore();
        f.Environment["VOLVO_ENCRYPTION_KEY"] = value;
        await Assert.ThrowsAsync<LoginRequiredException>(() => f.SaveAsync());
        Assert.Equal(0, f.Native.Writes);
        Assert.False(new FileTokenKey(f.Get, f.Store.DatabasePath).Exists);
    }

    [Fact]
    public async Task Persisted_provider_never_changes_on_missing_key_or_new_environment_key()
    {
        using var f = new TestStore();
        await f.SaveAsync();
        f.Native.Unavailable = true;
        f.Environment["VOLVO_ENCRYPTION_KEY"] = Convert.ToBase64String(
            RandomNumberGenerator.GetBytes(32)
        );
        await Assert.ThrowsAsync<LoginRequiredException>(() => f.Auth().StatusAsync(default));
        Assert.False(new FileTokenKey(f.Get, f.Store.DatabasePath).Exists);
    }

    [Fact]
    public async Task External_key_is_not_deleted_on_logout()
    {
        using var f = new TestStore();
        var external = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        f.Environment["VOLVO_ENCRYPTION_KEY"] = external;
        await f.SaveAsync();
        Assert.Equal("external", (await f.Auth().StatusAsync(default)).KeyProvider);
        await f.Auth().LogoutAsync(default);
        Assert.Equal(external, f.Get("VOLVO_ENCRYPTION_KEY"));
        Assert.Equal(0, f.Native.Writes);
    }

    [Fact]
    public void Orphan_file_key_is_reused_before_trying_native_and_corrupt_orphan_fails()
    {
        using var f = new TestStore();
        var file = new FileTokenKey(f.Get, f.Store.DatabasePath);
        var expected = file.Create();
        var keys = new TokenKeys(f.Get, f.Store.DatabasePath, f.Native);
        var actual = keys.Select();
        Assert.Equal(KeyProvider.File, actual.Provider);
        Assert.Equal(expected, actual.Key);
        Assert.Equal(0, f.Native.Writes);
        File.WriteAllBytes(file.PathName, [1]);
        Assert.Throws<LoginRequiredException>(() => keys.Select());
    }

    [Fact]
    public void Cipher_uses_fresh_nonce_and_rejects_tampering_and_wrong_keys()
    {
        using var f = new TestStore();
        var key = RandomNumberGenerator.GetBytes(32);
        var first = TokenCipher.Encrypt(f.Credentials(), key);
        var second = TokenCipher.Encrypt(f.Credentials(), key);
        Assert.NotEqual(first, second);
        Assert.Equal("CLIENT-SECRET-PRIVATE", TokenCipher.Decrypt(first, key).ClientSecret);
        first[^1] ^= 1;
        Assert.ThrowsAny<CryptographicException>(() => TokenCipher.Decrypt(first, key));
        Assert.ThrowsAny<CryptographicException>(() =>
            TokenCipher.Decrypt(second, RandomNumberGenerator.GetBytes(32))
        );
    }

    [Fact]
    public async Task Logout_removes_secrets_and_selection_before_retryable_key_cleanup()
    {
        using var f = new TestStore();
        await f.SaveAsync();
        await using (var stateLock = await f.Store.LockAsync(default))
        await using (var db = await f.Store.OpenAsync(default))
        {
            db.Selections.Add(new Selection { Vin = "private-vin" });
            await db.SaveChangesAsync();
        }
        f.Native.DeleteFails = true;
        await Assert.ThrowsAsync<LoginRequiredException>(() => f.Auth().LogoutAsync(default));
        Assert.Equal("cleanup_required", (await f.Auth().StatusAsync(default)).State);
        await using (var stateLock = await f.Store.LockAsync(default))
        await using (var db = await f.Store.OpenAsync(default))
        {
            Assert.Empty(await db.Credentials.ToListAsync());
            Assert.Empty(await db.Selections.ToListAsync());
            Assert.Single(await db.KeyCleanups.ToListAsync());
        }
        await Assert.ThrowsAsync<LoginRequiredException>(() => f.Auth().BeginLoginAsync(default));
        f.Native.DeleteFails = false;
        await f.Auth().LogoutAsync(default);
        Assert.Null(f.Native.Key);
        Assert.Equal("signed_out", (await f.Auth().StatusAsync(default)).State);
    }

    [Fact]
    public async Task Concurrent_login_or_logout_invalidates_browser_ticket_even_if_previously_signed_out()
    {
        using var f = new TestStore();
        var auth = f.Auth();
        var old = await auth.BeginLoginAsync(default);
        await auth.LogoutAsync(default);
        await Assert.ThrowsAsync<LoginRequiredException>(() =>
            auth.CommitLoginAsync(old, f.Credentials(), default)
        );
        var first = await auth.BeginLoginAsync(default);
        var second = await auth.BeginLoginAsync(default);
        await auth.CommitLoginAsync(first, f.Credentials(), default);
        await Assert.ThrowsAsync<LoginRequiredException>(() =>
            auth.CommitLoginAsync(second, f.Credentials(), default)
        );
    }

    [Fact]
    public async Task Unsafe_permissions_and_linked_data_paths_are_rejected()
    {
        if (OperatingSystem.IsWindows())
            return;
        using var f = new TestStore();
        PrivateFiles.PrepareDirectory(f.Environment["VOLVO_DATA_DIR"]);
        File.SetUnixFileMode(
            f.Environment["VOLVO_DATA_DIR"],
            UnixFileMode.UserRead
                | UnixFileMode.UserWrite
                | UnixFileMode.UserExecute
                | UnixFileMode.OtherRead
        );
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => f.Store.LockAsync(default));
        File.SetUnixFileMode(
            f.Environment["VOLVO_DATA_DIR"],
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
        );
        var link = Path.Combine(f.Root, "link");
        Directory.CreateSymbolicLink(link, f.Environment["VOLVO_DATA_DIR"]);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            new LocalStore(link).LockAsync(default)
        );
    }

    [Fact]
    public async Task Database_or_lock_links_are_rejected()
    {
        if (OperatingSystem.IsWindows())
            return;
        using var f = new TestStore();
        await f.Auth().StatusAsync(default);
        File.Delete(f.Store.DatabasePath);
        File.CreateSymbolicLink(f.Store.DatabasePath, Path.Combine(f.Root, "target"));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => f.Auth().StatusAsync(default));
    }

    [Fact]
    public void File_key_rejects_unsafe_permissions_symlinks_and_missing_keys()
    {
        if (OperatingSystem.IsWindows())
            return;
        using var f = new TestStore();
        var file = new FileTokenKey(f.Get, f.Store.DatabasePath);
        _ = file.Create();
        File.SetUnixFileMode(
            file.PathName,
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.OtherRead
        );
        Assert.Throws<UnauthorizedAccessException>(() => file.Load());
        File.SetUnixFileMode(file.PathName, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        File.Delete(file.PathName);
        File.CreateSymbolicLink(file.PathName, Path.Combine(f.Root, "missing"));
        Assert.True(file.Exists);
        Assert.Throws<UnauthorizedAccessException>(() => file.Load());
    }
}
