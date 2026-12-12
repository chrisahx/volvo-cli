using System.Net;
using System.Text.Json;
using Volvo.Cli;
using Volvo.Cli.Auth;
using Volvo.Cli.Commands;
using Volvo.Cli.Storage;
using Volvo.Core.Models;
using Volvo.Tests.Core;

namespace Volvo.Tests.Cli;

public sealed class TelemetryTests
{
    private const string First = "YV1TEST1234567890";
    private const string Second = "YV2TEST1234567890";

    [Theory]
    [InlineData("battery", "energy/v2/vehicles/" + First + "/state")]
    [InlineData("charging", "energy/v2/vehicles/" + First + "/state")]
    [InlineData("vehicle", "connected-vehicle/v2/vehicles/" + First)]
    [InlineData("commands", "connected-vehicle/v2/vehicles/" + First + "/commands")]
    [InlineData(
        "command-accessibility",
        "connected-vehicle/v2/vehicles/" + First + "/command-accessibility"
    )]
    public async Task Explicit_vin_reads_only_the_requested_endpoint(string command, string path)
    {
        using var f = new TestStore();
        await SaveAsync(f);
        var calls = 0;
        using var http = new HttpClient(
            new ResourceHandler(request =>
            {
                calls++;
                Assert.Equal("/" + path, request.RequestUri!.AbsolutePath);
                Assert.Equal(
                    "API-KEY-PRIVATE",
                    Assert.Single(request.Headers.GetValues("vcc-api-key"))
                );
                return Reply("{}");
            })
        );
        var result = await RunAsync(f, http, command, "--vin", First);
        Assert.Equal(0, result.Exit);
        Assert.Equal(1, calls);
        Assert.Equal(First, result.Json.GetProperty("data").GetProperty("vin").GetString());
        Assert.DoesNotContain("PRIVATE", result.Json.GetRawText());
    }

    [Fact]
    public async Task Vehicle_list_command_is_instantiable_and_preserves_wire_list()
    {
        using var f = new TestStore();
        await SaveAsync(f);
        using var http = new HttpClient(
            new ResourceHandler(request =>
            {
                Assert.Equal("/connected-vehicle/v2/vehicles", request.RequestUri!.AbsolutePath);
                return Reply("{\"data\":[{\"vin\":\"" + First + "\"}]}");
            })
        );
        var result = await RunAsync(f, http, "vehicles");
        Assert.Equal(0, result.Exit);
        var list = result
            .Json.GetProperty("data")
            .GetProperty("sections")
            .GetProperty("vehicles")
            .GetProperty("data")
            .GetProperty("data");
        Assert.Equal(First, list[0].GetProperty("vin").GetString());
    }

    [Fact]
    public async Task Selected_vin_survives_restart_but_explicit_vin_wins()
    {
        using var f = new TestStore();
        await SaveAsync(f);
        using var http = new HttpClient(
            new ResourceHandler(request =>
                request.RequestUri!.AbsolutePath.EndsWith("/vehicles", StringComparison.Ordinal)
                    ? Reply("{\"data\":[{\"vin\":\"" + First + "\"},{\"vin\":\"" + Second + "\"}]}")
                    : Reply("{}")
            )
        );
        Assert.Equal(0, (await RunAsync(f, http, "vehicle", "select", First)).Exit);
        var saved = await RunAsync(f, http, "battery");
        Assert.Equal(First, saved.Json.GetProperty("data").GetProperty("vin").GetString());
        var explicitRead = await RunAsync(f, http, "battery", "--vin", Second);
        Assert.Equal(Second, explicitRead.Json.GetProperty("data").GetProperty("vin").GetString());
    }

    [Fact]
    public async Task Sole_vehicle_is_used_but_multiple_vehicles_never_choose_first()
    {
        using var f = new TestStore();
        await SaveAsync(f);
        var many = true;
        using var http = new HttpClient(
            new ResourceHandler(request =>
                request.RequestUri!.AbsolutePath.EndsWith("/vehicles", StringComparison.Ordinal)
                    ? Reply(
                        many
                            ? "{\"data\":[{\"vin\":\""
                                + First
                                + "\"},{\"vin\":\""
                                + Second
                                + "\"}]}"
                            : "{\"data\":[{\"vin\":\"" + First + "\"}]}"
                    )
                    : Reply("{}")
            )
        );
        var selection = await RunAsync(f, http, "battery");
        Assert.Equal(2, selection.Exit);
        Assert.Equal(
            "vehicle_selection_required",
            selection.Json.GetProperty("error").GetProperty("code").GetString()
        );
        many = false;
        Assert.Equal(0, (await RunAsync(f, http, "battery")).Exit);
    }

    [Fact]
    public async Task Selection_requires_authorized_membership_and_account_identity()
    {
        using var f = new TestStore();
        await SaveAsync(f);
        using var http = new HttpClient(new ResourceHandler(_ => Reply("{\"data\":[]}")));
        Assert.Equal(2, (await RunAsync(f, http, "vehicle", "select", First)).Exit);
        var auth = f.Auth();
        var config = await auth.ResourceConfigurationAsync(default);
        var bound = auth.ForAccount(config.Identity);
        await SaveAsync(f);
        await Assert.ThrowsAsync<LoginRequiredException>(async () =>
            await bound.GetAccessTokenAsync()
        );
        await Assert.ThrowsAsync<LoginRequiredException>(() =>
            new VehicleSelection(f.Store).SaveAsync(config.Identity, First, default)
        );
    }

    [Fact]
    public async Task Aggregate_reports_partial_failure_without_requesting_location()
    {
        using var f = new TestStore();
        await SaveAsync(f);
        var paths = new List<string>();
        using var http = new HttpClient(
            new ResourceHandler(request =>
            {
                var path = request.RequestUri!.AbsolutePath;
                paths.Add(path);
                return path.EndsWith("/doors", StringComparison.Ordinal)
                    ? Reply("SECRET", HttpStatusCode.Forbidden)
                    : Reply(
                        "{\"batteryChargeLevel\":{\"status\":\"ERROR\",\"code\":\"NOT_SUPPORTED\"},\"unknown\":null}"
                    );
            })
        );
        var result = await RunAsync(f, http, "status", "--vin", First);
        Assert.Equal(1, result.Exit);
        Assert.Equal(3, paths.Count);
        Assert.DoesNotContain(paths, p => p.Contains("location"));
        var sections = result.Json.GetProperty("data").GetProperty("sections");
        Assert.Equal(
            "permission_denied",
            sections.GetProperty("doors").GetProperty("error").GetProperty("code").GetString()
        );
        Assert.Equal(
            JsonValueKind.Null,
            sections.GetProperty("energy").GetProperty("data").GetProperty("unknown").ValueKind
        );
        Assert.False(sections.GetProperty("energy").TryGetProperty("error", out _));
        Assert.DoesNotContain("SECRET", result.Json.GetRawText());
    }

    [Fact]
    public async Task Explicit_sections_deduplicate_and_allow_location()
    {
        using var f = new TestStore();
        await SaveAsync(f);
        var count = 0;
        using var http = new HttpClient(
            new ResourceHandler(request =>
            {
                count++;
                Assert.Contains("/location/v1/", request.RequestUri!.AbsolutePath);
                return Reply("{\"data\":{\"geometry\":{\"coordinates\":[12,57]}}}");
            })
        );
        var result = await RunAsync(
            f,
            http,
            "status",
            "--vin",
            First,
            "--sections",
            "location,location"
        );
        Assert.Equal(0, result.Exit);
        Assert.Equal(1, count);
    }

    [Fact]
    public async Task Known_missing_scope_fails_without_resource_http()
    {
        using var f = new TestStore();
        await SaveAsync(f, ["openid", "conve:vehicle_relation"]);
        using var http = new HttpClient(
            new ResourceHandler(_ => throw new Exception("Unexpected HTTP"))
        );
        var result = await RunAsync(f, http, "battery", "--vin", First);
        Assert.Equal(3, result.Exit);
        Assert.Equal(
            "scope_required",
            result.Json.GetProperty("error").GetProperty("code").GetString()
        );
    }

    [Theory]
    [InlineData("battery", "--sections", "energy")]
    [InlineData("status", "--sections", "voc-subscription")]
    [InlineData("status", "--sections", ",")]
    [InlineData("battery", "--vin", "../bad")]
    public async Task Invalid_arguments_have_stable_exit_without_resource_http(
        string command,
        string option,
        string value
    )
    {
        using var f = new TestStore();
        await SaveAsync(f);
        using var http = new HttpClient(
            new ResourceHandler(_ => throw new Exception("Unexpected HTTP"))
        );
        Assert.Equal(2, (await RunAsync(f, http, command, option, value)).Exit);
    }

    [Fact]
    public void Read_scope_policy_is_a_subset_of_owner_grant_and_excludes_mutations()
    {
        foreach (
            var section in new[]
            {
                "vehicle",
                "capabilities",
                "energy",
                "location",
                "odometer",
                "doors",
                "windows",
                "tyres",
                "diagnostics",
                "engine-diagnostics",
                "engine-status",
                "fuel",
                "brakes",
                "warnings",
                "statistics",
                "commands",
                "command-accessibility",
            }
        )
            Assert.All(ReadPolicy.Scopes(section), scope => Assert.DoesNotContain("write", scope));
        Assert.Throws<AuthFlowException>(() => ReadPolicy.Scopes("unlock"));
        Assert.Throws<AuthFlowException>(() => ReadPolicy.Scopes("voc-subscription"));
    }

    [Fact]
    public async Task Human_rendering_escapes_markup_and_converts_watts_without_mutating_json()
    {
        using var f = new TestStore();
        await SaveAsync(f);
        using var http = new HttpClient(
            new ResourceHandler(_ =>
                Reply(
                    "{\"chargingPower\":{\"value\":7200,\"unit\":\"W\"},\"chargingStatus\":{\"value\":\"[red]NEW[/]\\u001b[31m\"}}"
                )
            )
        );
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        var runtime = new AuthRuntime(http, null!, null!) { Clock = f.Clock };
        Assert.Equal(
            0,
            await CliApplication.RunAsync(
                ["charging", "--vin", First],
                f.Get,
                stdout,
                stderr,
                default,
                f.Native,
                runtime
            )
        );
        Assert.Contains("7.2 kW", stdout.ToString());
        Assert.Contains("[red]NEW[/]", stdout.ToString());
        Assert.DoesNotContain("\u001b[31m", stdout.ToString(), StringComparison.Ordinal);
        Assert.Contains("unknown age", stdout.ToString());
        var json = await RunAsync(f, http, "charging", "--vin", First);
        var power = json
            .Json.GetProperty("data")
            .GetProperty("sections")
            .GetProperty("energy")
            .GetProperty("data")
            .GetProperty("chargingPower");
        Assert.Equal(7200, power.GetProperty("value").GetInt32());
        Assert.Equal("W", power.GetProperty("unit").GetString());
    }

    [Fact]
    public async Task Rate_limit_metadata_survives_top_level_and_partial_json_errors()
    {
        using var f = new TestStore();
        await SaveAsync(f);
        const string trace = "00-0123456789abcdef0123456789abcdef-0123456789abcdef-01";
        using var http = new HttpClient(
            new ResourceHandler(_ =>
            {
                var response = Reply("PRIVATE-RESPONSE", HttpStatusCode.TooManyRequests);
                response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(
                    TimeSpan.FromMinutes(2)
                );
                response.Headers.Add("traceparent", trace);
                return response;
            })
        );
        var single = await RunAsync(f, http, "battery", "--vin", First);
        var partial = await RunAsync(f, http, "status", "--vin", First, "--sections", "energy");
        Assert.Equal(1, single.Exit);
        Assert.Equal(1, partial.Exit);
        foreach (
            var error in new[]
            {
                single.Json.GetProperty("error"),
                partial
                    .Json.GetProperty("data")
                    .GetProperty("sections")
                    .GetProperty("energy")
                    .GetProperty("error"),
            }
        )
        {
            Assert.Equal("rate_limited", error.GetProperty("code").GetString());
            Assert.Equal(120, error.GetProperty("retryAfterSeconds").GetDouble());
            Assert.Equal(trace, error.GetProperty("requestId").GetString());
            Assert.DoesNotContain("PRIVATE", error.GetRawText());
        }
    }

    [Fact]
    public async Task Interactive_choice_is_explicit_and_does_not_change_persistent_selection()
    {
        using var f = new TestStore();
        await SaveAsync(f);
        using var http = new HttpClient(
            new ResourceHandler(_ =>
                Reply("{\"data\":[{\"vin\":\"" + First + "\"},{\"vin\":\"" + Second + "\"}]}")
            )
        );
        var choicesSeen = false;
        var session = new TelemetrySession(
            f.Auth(),
            new VehicleSelection(f.Store),
            http,
            (choices, _) =>
            {
                Assert.Equal(new[] { First, Second }, choices);
                choicesSeen = true;
                return Task.FromResult(Second);
            }
        );
        await session.InitializeAsync(default);
        Assert.Equal(Second, await session.ResolveVinAsync(null, default));
        Assert.True(choicesSeen);
        var config = await f.Auth().ResourceConfigurationAsync(default);
        Assert.Null(await new VehicleSelection(f.Store).GetAsync(config.Identity, default));
    }

    [Fact]
    public async Task Valid_unsupported_energy_is_success_not_partial_failure()
    {
        using var f = new TestStore();
        await SaveAsync(f);
        using var http = new HttpClient(
            new ResourceHandler(_ =>
                Reply("{\"chargingPower\":{\"status\":\"ERROR\",\"code\":\"NOT_SUPPORTED\"}}")
            )
        );
        var result = await RunAsync(f, http, "charging", "--vin", First);
        Assert.Equal(0, result.Exit);
        Assert.False(result.Json.GetProperty("data").GetProperty("partial").GetBoolean());
    }

    private static async Task SaveAsync(TestStore f, string[]? scopes = null) =>
        await f.SaveAsync(
            tokens: new VolvoTokens
            {
                AccessToken = "ACCESS-PRIVATE",
                RefreshToken = "REFRESH-PRIVATE",
                AccessExpiresAt = f.Clock.GetUtcNow().AddHours(1),
                Scopes = scopes,
            }
        );

    private static HttpResponseMessage Reply(
        string body,
        HttpStatusCode status = HttpStatusCode.OK
    ) => new(status) { Content = new StringContent(body) };

    private static async Task<(int Exit, JsonElement Json)> RunAsync(
        TestStore f,
        HttpClient http,
        params string[] args
    )
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        var runtime = new AuthRuntime(http, null!, null!) { Clock = f.Clock };
        var exit = await CliApplication.RunAsync(
            [.. args, "--json"],
            f.Get,
            stdout,
            stderr,
            default,
            f.Native,
            runtime
        );
        Assert.Equal("", stderr.ToString());
        Assert.DoesNotContain('\u001b', stdout.ToString());
        Assert.Single(stdout.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries));
        using var document = JsonDocument.Parse(stdout.ToString());
        return (exit, document.RootElement.Clone());
    }
}
