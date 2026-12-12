using System.Text.Json;
using System.Text.RegularExpressions;
using Volvo.Cli;
using Volvo.Cli.Auth;
using Volvo.Cli.Commands;
using Volvo.Core;

namespace Volvo.Tests.Cli;

[CollectionDefinition("Help environment", DisableParallelization = true)]
public sealed class HelpEnvironmentCollection;

[Collection("Help environment")]
public sealed class HelpTests
{
    // Independent inventory: compare with Spectre's rendered registrations below,
    // so adding a command requires a help expectation rather than silently skipping it.
    public static TheoryData<string, string> Surfaces =>
        new()
        {
            { "", "Read-only Volvo CLI" },
            { "vehicles", "authorized for the current account" },
            { "vehicle", "Without a subcommand, read vehicle details" },
            { "vehicle select", "Requires membership" },
            { "auth", "status reads local metadata" },
            { "auth login", "Interactive Volvo consent using PKCE" },
            { "auth refresh", "one unattended refresh attempt" },
            { "auth status", "not a live authentication check" },
            { "auth logout", "not remote Volvo revocation" },
            { "capabilities", "not a guarantee of all vehicle features" },
            { "battery", "same complete Energy state response" },
            { "charging", "not distinct endpoints or filtered views" },
            { "location", "not live tracking" },
            { "odometer", "retains provider units and source timestamps" },
            { "doors", "central-lock states" },
            { "windows", "window and sunroof states" },
            { "tyres", "not numerical tyre pressures" },
            { "diagnostics", "Workshop diagnostics include service" },
            { "engine-diagnostics", "oil-level and engine-coolant-level warnings" },
            { "engine-status", "Does not start or stop the engine" },
            { "fuel", "not a range estimate" },
            { "brakes", "brakeFluidLevelWarning" },
            { "warnings", "Not a complete list of all dashboard" },
            { "statistics", "trip meters 1/2 and average fuel consumption" },
            { "commands", "not CLI command help" },
            { "command-accessibility", "unavailable reason" },
            { "status", "sequential, non-atomic observations" },
        };

    [Theory]
    [MemberData(nameof(Surfaces))]
    public async Task Every_help_surface_has_meaningful_prose_options_examples_and_no_side_effects(
        string command,
        string meaning
    )
    {
        var args = Words(command);
        var plain = await RunAsync([.. args, "--help"]);
        var json = await RunAsync(["--json", .. args, "--help"]);
        Assert.Equal(0, plain.Exit);
        Assert.Equal(0, json.Exit);
        using var document = JsonDocument.Parse(json.Out);
        var wrapped = document.RootElement.GetProperty("data").GetProperty("text").GetString()!;
        Assert.Equal(Normalize(plain.Out), Normalize(wrapped));
        var help = Normalize(plain.Out);
        Assert.Contains(meaning, help);
        Assert.Contains("USAGE: volvo" + (command.Length == 0 ? " " : " " + command + " "), help);
        Assert.Contains("EXAMPLES: volvo", help);
        Assert.Contains("--help", help);
        Assert.Contains("GLOBAL OPTIONS: --json", help);
        Assert.Contains("without interactive prompts", help);
        Assert.Equal(command.Length == 0, Options(help).Contains("--version"));
        Assert.Equal(command == "status", help.Contains("--sections"));

        var read =
            command is "vehicle" or "status" || CommandHelp.ReadSummaries.ContainsKey(command);
        Assert.Equal(read, Options(help).Contains("--vin"));
        if (read)
        {
            Assert.Contains("--vin overrides saved selection", help);
            Assert.Contains("then the sole authorized vehicle", help);
            Assert.Contains("choice is temporary", help);
            Assert.Contains("JSON/redirected mode requires an unambiguous VIN", help);
            if (command != "status")
                Assert.Equal(2, (await RunAsync([.. args, "--sections", "energy", "--json"])).Exit);
        }
        Assert.Equal(command == "vehicle select", help.Contains("ARGUMENTS: <VIN>"));
        Assert.Equal(command == "auth login", Options(help).Contains("--manual"));
        Assert.Equal(command == "auth login", Options(help).Contains("--no-browser"));
    }

    [Theory]
    [InlineData("GITHUB_ACTIONS", "true")]
    [InlineData("FORCE_COLOR", "3")]
    public async Task Json_help_stays_plain_when_environment_enables_terminal_styling(
        string variable,
        string value
    )
    {
        var previous = Environment.GetEnvironmentVariable(variable);
        Environment.SetEnvironmentVariable(variable, value);
        try
        {
            await Every_help_surface_has_meaningful_prose_options_examples_and_no_side_effects(
                "location",
                "not live tracking"
            );
        }
        finally
        {
            Environment.SetEnvironmentVariable(variable, previous);
        }
    }

    [Fact]
    public async Task Inventory_matches_every_registered_command_and_branch()
    {
        var expected = Surfaces.Select(row => (string)row[0]).ToHashSet(StringComparer.Ordinal);
        var actual = new HashSet<string>(StringComparer.Ordinal) { "" };
        var pending = new Queue<string>();
        pending.Enqueue("");
        while (pending.TryDequeue(out var parent))
        {
            var help = (await RunAsync([.. Words(parent), "--help"])).Out;
            var table = help.Split("COMMANDS:").Skip(1).SingleOrDefault();
            if (table is null)
                continue;
            foreach (Match match in Regex.Matches(table, @"(?m)^    ([a-z][a-z-]*)(?: |$)"))
            {
                var path = (parent + " " + match.Groups[1].Value).Trim();
                Assert.True(actual.Add(path), "Duplicate registration: " + path);
                pending.Enqueue(path);
            }
        }
        Assert.Equal(expected.Order(), actual.Order());
    }

    [Fact]
    public async Task Status_help_names_exactly_the_accepted_sections_and_real_defaults()
    {
        var help = Normalize((await RunAsync(["status", "--help"])).Out);
        var list = Regex.Match(help, @"Valid sections: (.*?)\.").Groups[1].Value;
        var documented = list.Split(", ");
        string[] candidates =
        [
            "vehicle",
            "capabilities",
            "energy",
            "location",
            .. CommandHelp.ReadSummaries.Keys,
        ];
        var accepted = candidates
            .Distinct()
            .Where(section =>
            {
                try
                {
                    ReadPolicy.Scopes(section);
                    return true;
                }
                catch (AuthFlowException)
                {
                    return false;
                }
            });
        Assert.Equal(accepted.Order(), documented.Order());
        Assert.Contains(
            "default sections: " + string.Join(',', ReadPolicy.Sections("status", null)),
            help
        );
        Assert.Contains("--sections replaces the default list", help);
        Assert.Contains("trims whitespace and reads duplicates only once", help);
        Assert.Contains("energy, not battery or charging", help);
        Assert.Contains("partial results and return exit 1", help);
        Assert.Contains("login consent alone never adds it", help);
    }

    [Fact]
    public async Task Important_login_location_and_selection_constraints_are_visible()
    {
        var login = Normalize((await RunAsync(["auth", "login", "--help"])).Out);
        foreach (
            var phrase in new[]
            {
                "full owner-approved scope list",
                "hidden inputs",
                "mutually exclusive",
                "without a listener or local certificate",
                "Listener modes require a trusted localhost certificate",
                "docs/authentication.md",
                "JSON/redirected login cannot perform initial consent",
            }
        )
            Assert.Contains(phrase, login);
        var location = Normalize((await RunAsync(["location", "--help"])).Out);
        Assert.Contains("longitude, latitude order, with optional altitude", location);
        Assert.Contains("measurement timestamp may be unavailable", location);
        var select = Normalize((await RunAsync(["vehicle", "select", "--help"])).Out);
        Assert.Contains("ARGUMENTS: <VIN>", select);
        Assert.Contains("does not change anything in the vehicle", select);
    }

    [Theory]
    [InlineData("--json location --help")]
    [InlineData("location --json --help")]
    [InlineData("location --help --json")]
    [InlineData("--json vehicle --help")]
    [InlineData("vehicle --json select --help")]
    [InlineData("auth --json login --help")]
    [InlineData("auth login --manual --no-browser --help --json")]
    public async Task Global_json_placements_wrap_help_without_executing_commands(string arguments)
    {
        var result = await RunAsync(Words(arguments));
        Assert.Equal(0, result.Exit);
        using var json = JsonDocument.Parse(result.Out);
        Assert.Contains(
            "USAGE:",
            json.RootElement.GetProperty("data").GetProperty("text").GetString()
        );
        Assert.Single(result.Out.Split('\n', StringSplitOptions.RemoveEmptyEntries));
    }

    [Theory]
    [InlineData("location --sections energy --json")]
    [InlineData("battery --sections energy --json")]
    [InlineData("vehicle --sections energy --json")]
    [InlineData("vehicles --vin YV1TEST1234567890 --json")]
    [InlineData("auth status --vin YV1TEST1234567890 --json")]
    [InlineData("auth refresh --manual --json")]
    [InlineData("vehicle select --vin YV1TEST1234567890 --json")]
    [InlineData("--json -- --help")]
    public async Task Unsupported_options_and_delimited_flags_remain_rejected(string arguments)
    {
        var result = await RunAsync(Words(arguments));
        Assert.Equal(2, result.Exit);
        using var json = JsonDocument.Parse(result.Out);
        Assert.True(json.RootElement.TryGetProperty("error", out _));
    }

    [Fact]
    public async Task No_arguments_still_shows_root_help_and_delimited_json_is_not_global()
    {
        var root = await RunAsync([]);
        Assert.Equal(0, root.Exit);
        Assert.Equal(Normalize((await RunAsync(["--help"])).Out), Normalize(root.Out));
        var helpBeforeDelimiter = await RunAsync(["location", "--help", "--", "--json"]);
        Assert.Equal(0, helpBeforeDelimiter.Exit);
        Assert.Contains("USAGE:", helpBeforeDelimiter.Out);
        Assert.False(helpBeforeDelimiter.Out.TrimStart().StartsWith('{'));
        var delimited = await RunAsync(["--", "--json"]);
        Assert.Equal(2, delimited.Exit);
        Assert.False(delimited.Out.TrimStart().StartsWith('{'));
        Assert.NotEmpty(delimited.Error);
    }

    private static string[] Words(string command) =>
        command.Split(' ', StringSplitOptions.RemoveEmptyEntries);

    private static string Normalize(string value) => Regex.Replace(value, @"\s+", " ").Trim();

    private static string Options(string help) =>
        help.Split("OPTIONS:", 2)[1].Split("COMMANDS:")[0];

    private static async Task<(int Exit, string Out, string Error)> RunAsync(string[] args)
    {
        using var fixture = new TestStore();
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        var guard = new HelpGuard();
        using var http = new HttpClient(guard);
        var runtime = new AuthRuntime(http, guard, guard);
        var result = await CliApplication.RunAsync(
            args,
            fixture.Get,
            stdout,
            stderr,
            default,
            fixture.Native,
            runtime
        );
        Assert.Equal(0, guard.Calls);
        Assert.Empty(Directory.EnumerateFileSystemEntries(fixture.Root));
        Assert.Equal(0, fixture.Native.Writes);
        Assert.Null(fixture.Native.Key);
        var delimiter = Array.IndexOf(args, "--");
        var json = args.Take(delimiter < 0 ? args.Length : delimiter).Contains("--json");
        if (json)
        {
            Assert.DoesNotContain('\u001b', stdout.ToString());
            // JSON escapes control characters, so inspect the decoded help as well.
            if (result == 0)
            {
                using var document = JsonDocument.Parse(stdout.ToString());
                Assert.DoesNotContain(
                    '\u001b',
                    document.RootElement.GetProperty("data").GetProperty("text").GetString()!
                );
            }
        }
        if (json || result == 0)
            Assert.Equal("", stderr.ToString());
        // Human help honors terminal ANSI detection; compare semantic text only.
        var text = Regex.Replace(stdout.ToString(), @"\x1b\[[0-9;]*m", "");
        return (result, text, stderr.ToString());
    }

    private sealed class HelpGuard : HttpMessageHandler, ILoginInteraction, ILoginCallbackHost
    {
        internal int Calls { get; private set; }
        public bool IsInteractive => true;

        private Exception Unexpected()
        {
            Calls++;
            return new InvalidOperationException(
                "Help must not access external services or terminal interaction."
            );
        }

        public ValueTask<string> ReadSecretAsync(string prompt, CancellationToken ct) =>
            throw Unexpected();

        public void WriteLine(string text) => throw Unexpected();

        public void OpenBrowser(Uri authorizationUri) => throw Unexpected();

        public Task<ICallbackReceiver> StartAsync(
            OAuthTransaction transaction,
            CancellationToken ct
        ) => throw Unexpected();

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken ct
        ) => throw Unexpected();
    }
}
