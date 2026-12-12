using System.Diagnostics;
using System.Text.Json;
using Volvo.Cli;

namespace Volvo.Tests.Cli;

public sealed class CommandTests
{
    [Theory]
    [InlineData("auth status --json", 0, "data")]
    [InlineData("auth logout --json", 0, "data")]
    [InlineData("auth login --json", 3, "error")]
    [InlineData("auth login --manual --json", 3, "error")]
    [InlineData("auth refresh --json", 3, "error")]
    [InlineData("vehicles --json", 3, "error")]
    [InlineData("unknown --json", 2, "error")]
    [InlineData("auth status --unexpected --json", 2, "error")]
    [InlineData("--help --json", 0, "data")]
    [InlineData("--version --json", 0, "data")]
    public async Task Json_is_one_object_with_no_ansi_prompts_or_stderr(
        string command,
        int expected,
        string property
    )
    {
        using var f = new TestStore();
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        var exit = await CliApplication.RunAsync(
            command.Split(' '),
            f.Get,
            stdout,
            stderr,
            default,
            f.Native
        );
        Assert.Equal(expected, exit);
        using var json = JsonDocument.Parse(stdout.ToString());
        Assert.True(json.RootElement.TryGetProperty(property, out _));
        Assert.DoesNotContain('\u001b', stdout.ToString());
        Assert.Equal("", stderr.ToString());
        Assert.Single(stdout.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries));
    }

    [Fact]
    public async Task Auth_status_never_prints_saved_secrets()
    {
        using var f = new TestStore();
        await f.SaveAsync();
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        Assert.Equal(
            0,
            await CliApplication.RunAsync(
                ["auth", "status", "--json"],
                f.Get,
                stdout,
                stderr,
                default,
                f.Native
            )
        );
        foreach (
            var secret in new[]
            {
                "ACCESS-PRIVATE",
                "REFRESH-PRIVATE",
                "CLIENT-SECRET-PRIVATE",
                "API-KEY-PRIVATE",
            }
        )
            Assert.DoesNotContain(secret, stdout.ToString() + stderr);
    }

    [Fact]
    public async Task Noninteractive_login_does_not_persist_environment_credentials()
    {
        using var f = new TestStore();
        f.Environment["VOLVO_CLIENT_SECRET"] = "SECRET";
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        var exit = await CliApplication.RunAsync(
            ["auth", "login", "--manual", "--json"],
            f.Get,
            stdout,
            stderr,
            default,
            f.Native
        );
        Assert.Equal(3, exit);
        Assert.Contains("authorization_required", stdout.ToString());
        Assert.DoesNotContain("SECRET", stdout.ToString());
        Assert.False(File.Exists(f.Store.DatabasePath));
    }

    [Fact]
    public async Task State_lock_blocks_another_process_until_released()
    {
        using var f = new TestStore();
        var stateLock = await f.Store.LockAsync(default);
        var assembly = typeof(CliApplication).Assembly.Location;
        // Project-reference output includes the CLI runtimeconfig/deps and native SQLite assets.
        var start = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        start.ArgumentList.Add(assembly);
        foreach (var arg in new[] { "auth", "status", "--json" })
            start.ArgumentList.Add(arg);
        start.Environment["VOLVO_DATA_DIR"] = f.Environment["VOLVO_DATA_DIR"];
        using var process = Process.Start(start)!;
        try
        {
            await Task.Delay(1000);
            Assert.False(process.HasExited);
            await stateLock.DisposeAsync();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            await process.WaitForExitAsync(timeout.Token);
            var stdout = await process.StandardOutput.ReadToEndAsync();
            var stderr = await process.StandardError.ReadToEndAsync();
            Assert.Equal(0, process.ExitCode);
            Assert.Equal("", stderr);
            using var json = JsonDocument.Parse(stdout);
            Assert.Equal(
                "signed_out",
                json.RootElement.GetProperty("data").GetProperty("state").GetString()
            );
        }
        finally
        {
            await stateLock.DisposeAsync();
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync();
            }
        }
    }

    [Fact]
    public void Absolute_xdg_paths_are_respected_and_relative_overrides_rejected()
    {
        using var f = new TestStore();
        Assert.Equal(
            f.Environment["VOLVO_DATA_DIR"],
            Volvo.Cli.Storage.LocalStore.DataDirectory(f.Get)
        );
        f.Environment["VOLVO_DATA_DIR"] = "relative";
        Assert.Throws<IOException>(() => Volvo.Cli.Storage.LocalStore.DataDirectory(f.Get));
    }
}
