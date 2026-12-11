using System.Diagnostics;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Volvo.Cli.Auth;

namespace Volvo.Cli.Storage;

internal sealed class LocalStore(string directory)
{
    private readonly string _directory = Path.GetFullPath(directory);
    internal string DatabasePath => Path.Combine(_directory, "volvo.db");

    internal async Task<FileStream> LockAsync(CancellationToken ct)
    {
        PrivateFiles.PrepareDirectory(_directory);
        var path = Path.Combine(_directory, "state.lock");
        var wait = Stopwatch.StartNew();
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                return PrivateFiles.Open(path, FileShare.None);
            }
            catch (IOException) when (wait.Elapsed < TimeSpan.FromSeconds(20))
            {
                await Task.Delay(TimeSpan.FromMilliseconds(100), ct);
            }
        }
    }

    // Always called under the cross-process state lock.
    internal async Task<LocalDatabase> OpenAsync(CancellationToken ct)
    {
        using (PrivateFiles.Open(DatabasePath, FileShare.ReadWrite)) { }
        foreach (var suffix in new[] { "-journal", "-wal", "-shm" })
        {
            var path = DatabasePath + suffix;
            PrivateFiles.RejectLink(path);
            if (File.Exists(path))
                FileTokenKey.ValidatePath(path, directory: false);
        }
        var connection = new SqliteConnectionStringBuilder
        {
            DataSource = DatabasePath,
            Pooling = false,
            DefaultTimeout = 5,
        };
        var db = new LocalDatabase(
            new DbContextOptionsBuilder<LocalDatabase>().UseSqlite(connection.ToString()).Options
        );
        try
        {
            await db.Database.MigrateAsync(ct);
            return db;
        }
        catch
        {
            await db.DisposeAsync();
            throw;
        }
    }

    internal static string DataDirectory(Func<string, string?> environment)
    {
        if (environment("VOLVO_DATA_DIR") is { } explicitPath)
        {
            if (!Path.IsPathFullyQualified(explicitPath))
                throw new IOException("VOLVO_DATA_DIR must be an absolute private directory.");
            return explicitPath;
        }
        if (OperatingSystem.IsLinux())
        {
            var xdg = environment("XDG_DATA_HOME");
            var root =
                xdg is not null && Path.IsPathFullyQualified(xdg)
                    ? xdg
                    : Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                        ".local",
                        "share"
                    );
            return Path.Combine(root, "volvo-cli");
        }
        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "volvo-cli"
        );
    }
}
