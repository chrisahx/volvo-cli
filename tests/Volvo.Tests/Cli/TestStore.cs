using Volvo.Cli.Auth;
using Volvo.Cli.Storage;
using Volvo.Core.Models;

namespace Volvo.Tests.Cli;

internal sealed class TestStore : IDisposable
{
    internal string Root { get; } =
        Path.Combine(CanonicalTempDirectory(), "volvo-test-" + Guid.NewGuid().ToString("N"));
    internal Dictionary<string, string> Environment { get; } = [];
    internal FakeNative Native { get; } = new();
    internal TestClock Clock { get; } = new();
    internal LocalStore Store { get; }

    internal TestStore()
    {
        PrivateFiles.PrepareDirectory(Root);
        Environment["VOLVO_DATA_DIR"] = Path.Combine(Root, "data");
        Environment["XDG_CONFIG_HOME"] = Path.Combine(Root, "config");
        Store = new LocalStore(Environment["VOLVO_DATA_DIR"]);
    }

    internal string? Get(string name) => Environment.GetValueOrDefault(name);

    internal LocalAuth Auth(
        Func<SavedCredentials, CancellationToken, Task<VolvoTokens>>? refresh = null
    ) =>
        new(
            Store,
            Clock,
            Get,
            refresh ?? ((_, _) => throw new InvalidOperationException("Unexpected refresh")),
            Native
        );

    internal SavedCredentials Credentials(VolvoTokens? tokens = null) =>
        new()
        {
            ClientId = "client-id-private",
            ClientSecret = "CLIENT-SECRET-PRIVATE",
            ApiKey = "API-KEY-PRIVATE",
            Tokens = tokens ?? Tokens(),
        };

    internal VolvoTokens Tokens(
        string access = "ACCESS-PRIVATE",
        string? refresh = "REFRESH-PRIVATE",
        int seconds = 300
    ) =>
        new()
        {
            AccessToken = access,
            RefreshToken = refresh,
            AccessExpiresAt = Clock.GetUtcNow().AddSeconds(seconds),
            Scopes = ["read:approved"],
        };

    internal async Task SaveAsync(LocalAuth? auth = null, VolvoTokens? tokens = null)
    {
        auth ??= Auth();
        var ticket = await auth.BeginLoginAsync(default);
        await auth.CommitLoginAsync(ticket, Credentials(tokens), default);
    }

    private static string CanonicalTempDirectory()
    {
        var full = Path.GetFullPath(Path.GetTempPath());
        var current = Path.GetPathRoot(full)!;
        foreach (
            var part in full[current.Length..]
                .Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries)
        )
        {
            current = Path.Combine(current, part);
            var info = new DirectoryInfo(current);
            if (info.LinkTarget is not null)
                current = info.ResolveLinkTarget(true)!.FullName;
        }
        return current;
    }

    public void Dispose()
    {
        var key = new FileTokenKey(Get, Store.DatabasePath);
        if (key.Exists)
            File.Delete(key.PathName);
        Directory.Delete(Root, recursive: true);
    }
}

internal sealed class TestClock : TimeProvider
{
    internal DateTimeOffset Now { get; set; } = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => Now;
}

internal sealed class FakeNative : INativeTokenStore
{
    internal byte[]? Key { get; set; }
    internal bool Unavailable { get; set; }
    internal bool DeleteFails { get; set; }
    internal int Writes { get; private set; }

    public byte[]? Read() => Unavailable ? throw new IOException("locked") : Key?.ToArray();

    public void Write(byte[] key)
    {
        if (Unavailable)
            throw new IOException("locked");
        Writes++;
        Key = key.ToArray();
    }

    public void Delete()
    {
        if (DeleteFails)
            throw new IOException("locked");
        Key = null;
    }
}
