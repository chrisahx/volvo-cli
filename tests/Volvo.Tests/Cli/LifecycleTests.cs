using Microsoft.EntityFrameworkCore;
using Volvo.Cli.Auth;
using Volvo.Core.Models;

namespace Volvo.Tests.Cli;

public sealed class LifecycleTests
{
    [Fact]
    public async Task Current_access_does_not_refresh_and_expiry_margin_does()
    {
        using var f = new TestStore();
        var refreshes = 0;
        var auth = f.Auth(
            (saved, _) =>
            {
                refreshes++;
                Assert.Equal("CLIENT-SECRET-PRIVATE", saved.ClientSecret);
                Assert.Equal("API-KEY-PRIVATE", saved.ApiKey);
                return Task.FromResult(f.Tokens("rotated"));
            }
        );
        await f.SaveAsync(auth);
        Assert.Equal("ACCESS-PRIVATE", await auth.GetAccessTokenAsync());
        Assert.Equal(0, refreshes);
        f.Clock.Now = f.Clock.Now.AddSeconds(241);
        Assert.Equal("rotated", await auth.GetAccessTokenAsync());
        Assert.Equal(1, refreshes);
        Assert.Equal("rotated", await f.Auth().GetAccessTokenAsync());
    }

    [Fact]
    public async Task Concurrent_readers_share_one_refresh_after_rereading_under_lock()
    {
        using var f = new TestStore();
        await f.SaveAsync();
        f.Clock.Now = f.Clock.Now.AddMinutes(6);
        var refreshes = 0;
        async Task<VolvoTokens> Refresh(SavedCredentials _, CancellationToken ct)
        {
            Interlocked.Increment(ref refreshes);
            await Task.Delay(50, ct);
            return f.Tokens("rotated");
        }
        var readers = Enumerable
            .Range(0, 5)
            .Select(_ => f.Auth(Refresh).GetAccessTokenAsync().AsTask());
        Assert.All(await Task.WhenAll(readers), token => Assert.Equal("rotated", token));
        Assert.Equal(1, refreshes);
    }

    [Fact]
    public async Task Rejected_token_refresh_does_not_renew_a_token_another_caller_already_replaced()
    {
        using var f = new TestStore();
        await f.SaveAsync();
        var refreshes = 0;
        var auth = f.Auth(
            (_, _) =>
            {
                refreshes++;
                return Task.FromResult(f.Tokens("new"));
            }
        );
        Assert.Equal("new", await auth.RenewAccessTokenAsync("ACCESS-PRIVATE"));
        Assert.Equal("new", await f.Auth().RenewAccessTokenAsync("ACCESS-PRIVATE"));
        Assert.Equal(1, refreshes);
    }

    [Fact]
    public async Task Omitted_refresh_token_and_scope_preserve_previous_values()
    {
        using var f = new TestStore();
        await f.SaveAsync();
        f.Clock.Now = f.Clock.Now.AddMinutes(6);
        var auth = f.Auth(
            (_, _) =>
                Task.FromResult(
                    new VolvoTokens
                    {
                        AccessToken = "new",
                        AccessExpiresAt = f.Clock.GetUtcNow().AddMinutes(5),
                    }
                )
        );
        await auth.GetAccessTokenAsync();
        Assert.Equal(["read:approved"], (await auth.StatusAsync(default)).Scopes!);
        f.Clock.Now = f.Clock.Now.AddMinutes(6);
        var next = f.Auth(
            (saved, _) =>
            {
                Assert.Equal("REFRESH-PRIVATE", saved.Tokens.RefreshToken);
                return Task.FromResult(f.Tokens("next"));
            }
        );
        Assert.Equal("next", await next.GetAccessTokenAsync());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Ambiguous_refresh_or_cancellation_is_never_replayed_after_restart(
        bool cancelled
    )
    {
        using var f = new TestStore();
        await f.SaveAsync();
        f.Clock.Now = f.Clock.Now.AddMinutes(6);
        var attempts = 0;
        var auth = f.Auth(
            (_, _) =>
            {
                attempts++;
                if (cancelled)
                    throw new OperationCanceledException();
                throw new HttpRequestException("lost response");
            }
        );
        await Assert.ThrowsAnyAsync<Exception>(async () => await auth.GetAccessTokenAsync());
        Assert.Equal("login_required", (await auth.StatusAsync(default)).State);
        await Assert.ThrowsAsync<LoginRequiredException>(async () =>
            await f.Auth().GetAccessTokenAsync()
        );
        Assert.Equal(1, attempts);
        await using var stateLock = await f.Store.LockAsync(default);
        await using var db = await f.Store.OpenAsync(default);
        Assert.True((await db.Credentials.SingleAsync()).RefreshPending);
    }

    [Fact]
    public async Task Rotation_is_saved_even_when_caller_cancels_after_response()
    {
        using var f = new TestStore();
        await f.SaveAsync();
        f.Clock.Now = f.Clock.Now.AddMinutes(6);
        using var cts = new CancellationTokenSource();
        var auth = f.Auth(
            (_, _) =>
            {
                cts.Cancel();
                return Task.FromResult(f.Tokens("rotated"));
            }
        );
        Assert.Equal("rotated", await auth.GetAccessTokenAsync(cts.Token));
        Assert.Equal("rotated", await f.Auth().GetAccessTokenAsync());
    }

    [Fact]
    public async Task Expired_refresh_or_no_refresh_requires_login_without_sending()
    {
        using var f = new TestStore();
        await f.SaveAsync(tokens: f.Tokens(refresh: null));
        f.Clock.Now = f.Clock.Now.AddMinutes(6);
        await Assert.ThrowsAsync<LoginRequiredException>(async () =>
            await f.Auth().GetAccessTokenAsync()
        );
        Assert.Equal("login_required", (await f.Auth().StatusAsync(default)).State);
    }
}
