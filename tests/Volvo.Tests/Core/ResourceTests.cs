using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Volvo.Core;
using Volvo.Core.Models;

namespace Volvo.Tests.Core;

public sealed class ResourceTests
{
    private const string Vin = "YV1TEST1234567890";

    [Theory]
    [InlineData(
        "vehicles",
        "connected-vehicle/v2/vehicles",
        "{\"data\":[{\"vin\":\"YV1TEST1234567890\"}]}"
    )]
    [InlineData(
        "vehicle",
        "connected-vehicle/v2/vehicles/" + Vin,
        "{\"vin\":\"YV1TEST1234567890\",\"modelYear\":2025}"
    )]
    [InlineData(
        "capabilities",
        "energy/v2/vehicles/" + Vin + "/capabilities",
        "{\"getEnergyState\":{\"isSupported\":true,\"chargingSystemStatus\":{\"isSupported\":false}}}"
    )]
    [InlineData(
        "energy",
        "energy/v2/vehicles/" + Vin + "/state",
        "{\"batteryChargeLevel\":{\"status\":\"OK\",\"value\":27,\"unit\":\"percentage\"}}"
    )]
    [InlineData(
        "location",
        "location/v1/vehicles/" + Vin + "/location",
        "{\"status\":0,\"data\":{\"type\":\"Feature\",\"geometry\":{\"type\":\"Point\",\"coordinates\":[12.3,57.4,10]}}}"
    )]
    [InlineData(
        "odometer",
        "connected-vehicle/v2/vehicles/" + Vin + "/odometer",
        "{\"odometer\":{\"value\":123,\"unit\":\"km\"}}"
    )]
    [InlineData(
        "doors",
        "connected-vehicle/v2/vehicles/" + Vin + "/doors",
        "{\"centralLock\":{\"value\":\"LOCKED\"}}"
    )]
    [InlineData(
        "windows",
        "connected-vehicle/v2/vehicles/" + Vin + "/windows",
        "{\"sunroof\":{\"value\":\"UNKNOWN_NEW_VALUE\"}}"
    )]
    [InlineData("warnings", "connected-vehicle/v2/vehicles/" + Vin + "/warnings", "{}")]
    [InlineData("diagnostics", "connected-vehicle/v2/vehicles/" + Vin + "/diagnostics", "{}")]
    [InlineData("engine", "connected-vehicle/v2/vehicles/" + Vin + "/engine", "{}")]
    [InlineData("engine-status", "connected-vehicle/v2/vehicles/" + Vin + "/engine-status", "{}")]
    [InlineData(
        "fuel",
        "connected-vehicle/v2/vehicles/" + Vin + "/fuel",
        "{\"fuelAmount\":{\"value\":12.5,\"unit\":\"l\"}}"
    )]
    [InlineData("brakes", "connected-vehicle/v2/vehicles/" + Vin + "/brakes", "{}")]
    [InlineData(
        "tyres",
        "connected-vehicle/v2/vehicles/" + Vin + "/tyres",
        "{\"status\":0,\"data\":{\"frontLeft\":{\"value\":\"WARNING\"}}}"
    )]
    [InlineData(
        "statistics",
        "connected-vehicle/v2/vehicles/" + Vin + "/statistics",
        "{\"status\":0,\"data\":{\"averageSpeed\":{\"value\":\"40\",\"unit\":\"km/h\"}}}"
    )]
    [InlineData(
        "commands",
        "connected-vehicle/v2/vehicles/" + Vin + "/commands",
        "{\"status\":0,\"data\":[{\"command\":\"NEW_COMMAND\",\"href\":\"https://untrusted.invalid/action\"}]}"
    )]
    [InlineData(
        "accessibility",
        "connected-vehicle/v2/vehicles/" + Vin + "/command-accessibility",
        "{\"data\":{\"availabilityStatus\":{\"value\":\"AVAILABLE\"}}}"
    )]
    public async Task Verified_paths_headers_and_distinct_wire_shapes(
        string operation,
        string path,
        string body
    )
    {
        using var http = new HttpClient(
            new ResourceHandler(request =>
            {
                Assert.Equal(HttpMethod.Get, request.Method);
                Assert.Equal("https://api.volvocars.com/" + path, request.RequestUri!.AbsoluteUri);
                Assert.Equal("Bearer ACCESS", request.Headers.Authorization!.ToString());
                Assert.Equal("KEY", Assert.Single(request.Headers.GetValues("vcc-api-key")));
                Assert.DoesNotContain("SECRET", request.ToString());
                return Reply(body);
            })
        );
        var client = new VolvoClient(http, new Tokens(), "KEY");
        var source = operation switch
        {
            "vehicles" => (await client.GetVehiclesAsync()).Source,
            "vehicle" => (await client.GetVehicleAsync(Vin)).Source,
            "capabilities" => (await client.GetCapabilitiesAsync(Vin)).Source,
            "energy" => (await client.GetEnergyStateAsync(Vin)).Source,
            "location" => (await client.GetLocationAsync(Vin)).Source,
            "odometer" => (await client.GetOdometerAsync(Vin)).Source,
            "doors" => (await client.GetDoorsAsync(Vin)).Source,
            "windows" => (await client.GetWindowsAsync(Vin)).Source,
            "warnings" => (await client.GetWarningsAsync(Vin)).Source,
            "diagnostics" => (await client.GetDiagnosticsAsync(Vin)).Source,
            "engine" => (await client.GetEngineDiagnosticsAsync(Vin)).Source,
            "engine-status" => (await client.GetEngineStatusAsync(Vin)).Source,
            "fuel" => (await client.GetFuelAsync(Vin)).Source,
            "brakes" => (await client.GetBrakesAsync(Vin)).Source,
            "tyres" => (await client.GetTyresAsync(Vin)).Source,
            "statistics" => (await client.GetStatisticsAsync(Vin)).Source,
            "commands" => (await client.GetCommandsAsync(Vin)).Source,
            _ => (await client.GetCommandAccessibilityAsync(Vin)).Source,
        };
        Assert.Equal(body, source.GetRawText());
        Assert.Empty(http.DefaultRequestHeaders);
    }

    [Fact]
    public async Task Energy_keeps_unknown_missing_null_unsupported_units_and_source_time()
    {
        const string body = """
            {"batteryChargeLevel":{"status":"OK","value":null,"unit":"percentage","updatedAt":"2024-01-01T00:00:00Z"},
             "chargingPower":{"status":"ERROR","code":"NOT_SUPPORTED","message":"unsupported"},
             "chargingStatus":{"status":"FUTURE","value":"NEW_STATE","extra":false},
             "futureField":{"value":42}}
            """;
        using var http = new HttpClient(new ResourceHandler(_ => Reply(body)));
        var result = await new VolvoClient(http, new Tokens(), "KEY").GetEnergyStateAsync(Vin);
        Assert.Equal(JsonValueKind.Null, result.Data.BatteryChargeLevel!.Value.ValueKind);
        Assert.Null(result.Data.ElectricRange);
        Assert.Equal(JsonValueKind.Undefined, result.Data.ChargingPower!.Value.ValueKind);
        Assert.Equal("NOT_SUPPORTED", result.Data.ChargingPower.Code);
        Assert.Equal("NEW_STATE", result.Data.ChargingStatus!.Value.GetString());
        Assert.Equal("2024-01-01T00:00:00Z", result.Data.BatteryChargeLevel.UpdatedAt);
        Assert.True(result.Data.AdditionalProperties!.ContainsKey("futureField"));
        Assert.True(result.Data.ChargingStatus.AdditionalProperties!.ContainsKey("extra"));
        Assert.False(result.Source.TryGetProperty("electricRange", out _));
        Assert.True(result.FetchedAt > DateTimeOffset.UtcNow.AddMinutes(-1));
    }

    [Fact]
    public async Task Single_rejection_renewal_uses_rejected_token_and_never_replays_twice()
    {
        var tokens = new Tokens();
        var count = 0;
        using var http = new HttpClient(
            new ResourceHandler(request =>
            {
                Assert.Equal(
                    count == 0 ? "ACCESS" : "NEW",
                    request.Headers.Authorization!.Parameter
                );
                count++;
                return Reply("PRIVATE", HttpStatusCode.Unauthorized);
            })
        );
        var error = await Assert.ThrowsAsync<VolvoApiException>(() =>
            new VolvoClient(http, tokens, "KEY").GetVehiclesAsync()
        );
        Assert.Equal("login_required", error.ErrorCode);
        Assert.Equal(2, count);
        Assert.Equal(1, tokens.Renewals);
        Assert.DoesNotContain("PRIVATE", error.ToString());
    }

    [Fact]
    public async Task Transient_and_401_share_four_request_budget()
    {
        var count = 0;
        using var http = new HttpClient(
            new ResourceHandler(_ =>
            {
                count++;
                var response = Reply(
                    "PRIVATE",
                    count == 2 ? HttpStatusCode.Unauthorized : HttpStatusCode.TooManyRequests
                );
                response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.Zero);
                return response;
            })
        );
        var error = await Assert.ThrowsAsync<VolvoApiException>(() =>
            new VolvoClient(http, new Tokens(), "KEY").GetVehiclesAsync()
        );
        Assert.Equal(4, count);
        Assert.Equal("rate_limited", error.ErrorCode);
        Assert.Equal(TimeSpan.Zero, error.RetryAfter);
    }

    [Fact]
    public async Task Retry_after_wait_is_cancellable()
    {
        var count = 0;
        using var http = new HttpClient(
            new ResourceHandler(_ =>
            {
                count++;
                var response = Reply("{}", HttpStatusCode.ServiceUnavailable);
                response.Headers.RetryAfter = new RetryConditionHeaderValue(
                    TimeSpan.FromSeconds(1)
                );
                return response;
            })
        );
        using var cancel = new CancellationTokenSource(100);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new VolvoClient(http, new Tokens(), "KEY").GetVehiclesAsync(cancel.Token)
        );
        Assert.Equal(1, count);
    }

    [Fact]
    public async Task Retry_after_beyond_deadline_returns_rate_limit_guidance_without_retrying()
    {
        var count = 0;
        using var http = new HttpClient(
            new ResourceHandler(_ =>
            {
                count++;
                var response = Reply("PRIVATE", HttpStatusCode.TooManyRequests);
                response.Headers.RetryAfter = new RetryConditionHeaderValue(
                    DateTimeOffset.UtcNow.AddMinutes(2)
                );
                return response;
            })
        );
        var error = await Assert.ThrowsAsync<VolvoApiException>(() =>
            new VolvoClient(http, new Tokens(), "KEY").GetVehiclesAsync()
        );
        Assert.Equal(1, count);
        Assert.Equal("rate_limited", error.ErrorCode);
        Assert.True(error.RetryAfter > TimeSpan.FromMinutes(1));
    }

    [Theory]
    [InlineData(403, "permission_denied")]
    [InlineData(404, "resource_not_found")]
    [InlineData(302, "api_error")]
    [InlineData(400, "api_error")]
    public async Task Unsafe_errors_and_redirects_are_not_replayed(int status, string code)
    {
        var count = 0;
        using var http = new HttpClient(
            new ResourceHandler(_ =>
            {
                count++;
                return Reply("SECRET-PRIVATE", (HttpStatusCode)status);
            })
        );
        var error = await Assert.ThrowsAsync<VolvoApiException>(() =>
            new VolvoClient(http, new Tokens(), "KEY").GetVehiclesAsync()
        );
        Assert.Equal(code, error.ErrorCode);
        Assert.Equal(1, count);
        Assert.DoesNotContain("SECRET", error.ToString());
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("{\"error\":{\"message\":\"SECRET\"}}")]
    [InlineData("invalid-SECRET")]
    public async Task Malformed_success_is_sanitized(string body)
    {
        using var http = new HttpClient(new ResourceHandler(_ => Reply(body)));
        var error = await Assert.ThrowsAsync<VolvoApiException>(() =>
            new VolvoClient(http, new Tokens(), "KEY").GetVehiclesAsync()
        );
        Assert.Equal("invalid_response", error.ErrorCode);
        Assert.DoesNotContain("SECRET", error.ToString());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Oversized_success_is_bounded_even_without_content_length(bool declaredLength)
    {
        using var http = new HttpClient(
            new ResourceHandler(_ =>
            {
                var bytes = new byte[2 * 1024 * 1024 + 1];
                HttpContent content = declaredLength
                    ? new ByteArrayContent(bytes)
                    : new StreamContent(new NonSeekableBody(bytes));
                if (!declaredLength)
                    Assert.Null(content.Headers.ContentLength);
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
            })
        );
        var error = await Assert.ThrowsAsync<VolvoApiException>(() =>
            new VolvoClient(http, new Tokens(), "KEY").GetVehiclesAsync()
        );
        Assert.Equal("response_too_large", error.ErrorCode);
    }

    [Fact]
    public async Task Network_errors_have_finite_attempts_and_no_inner_secret()
    {
        var count = 0;
        using var http = new HttpClient(
            new ResourceHandler(_ =>
            {
                count++;
                throw new HttpRequestException("SECRET");
            })
        );
        var error = await Assert.ThrowsAsync<VolvoApiException>(() =>
            new VolvoClient(http, new Tokens(), "KEY").GetVehiclesAsync()
        );
        Assert.Equal(4, count);
        Assert.Equal("network_error", error.ErrorCode);
        Assert.DoesNotContain("SECRET", error.ToString());
    }

    [Theory]
    [InlineData("../../secrets")]
    [InlineData("YV1TEST123456789I")]
    [InlineData("yv1test1234567890")]
    public async Task Invalid_vin_never_reaches_transport(string vin)
    {
        using var http = new HttpClient(
            new ResourceHandler(_ => throw new Exception("Unexpected HTTP"))
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            new VolvoClient(http, new Tokens(), "KEY").GetEnergyStateAsync(vin)
        );
    }

    [Fact]
    public async Task Typed_connected_signals_keep_numeric_values_nulls_and_unknown_top_level_fields()
    {
        using var http = new HttpClient(
            new ResourceHandler(_ =>
                Reply(
                    "{\"odometer\":{\"value\":123,\"unit\":\"km\",\"timestamp\":null},\"futureScalar\":true,\"futureNull\":null}"
                )
            )
        );
        var result = await new VolvoClient(http, new Tokens(), "KEY").GetOdometerAsync(Vin);
        Assert.Equal(123, result.Data.Odometer!.Value.GetInt32());
        Assert.Null(result.Data.Odometer.Timestamp);
        Assert.True(result.Data.AdditionalProperties!["futureScalar"].GetBoolean());
        Assert.Equal(JsonValueKind.Null, result.Data.AdditionalProperties["futureNull"].ValueKind);
        Assert.Equal(
            JsonValueKind.Null,
            result.Source.GetProperty("odometer").GetProperty("timestamp").ValueKind
        );
    }

    [Theory]
    [InlineData("00-0123456789abcdef0123456789abcdef-0123456789abcdef-01", true)]
    [InlineData("SECRET-PRIVATE", false)]
    public async Task Diagnostic_request_id_is_a_validated_trace_id_only(string id, bool valid)
    {
        using var http = new HttpClient(
            new ResourceHandler(_ =>
            {
                var response = Reply("PRIVATE", HttpStatusCode.Forbidden);
                response.Headers.TryAddWithoutValidation("traceparent", id);
                return response;
            })
        );
        var error = await Assert.ThrowsAsync<VolvoApiException>(() =>
            new VolvoClient(http, new Tokens(), "KEY").GetVehiclesAsync()
        );
        Assert.Equal(valid ? id : null, error.RequestId);
    }

    private static HttpResponseMessage Reply(
        string body,
        HttpStatusCode code = HttpStatusCode.OK
    ) => new(code) { Content = new StringContent(body) };

    private sealed class NonSeekableBody(byte[] bytes) : MemoryStream(bytes)
    {
        public override bool CanSeek => false;
    }

    private sealed class Tokens : IVolvoTokenProvider
    {
        internal int Renewals { get; private set; }

        public ValueTask<string> GetAccessTokenAsync(
            CancellationToken cancellationToken = default
        ) => ValueTask.FromResult("ACCESS");

        public ValueTask<string> RenewAccessTokenAsync(
            string rejectedAccessToken,
            CancellationToken cancellationToken = default
        )
        {
            Assert.Equal("ACCESS", rejectedAccessToken);
            Renewals++;
            return ValueTask.FromResult("NEW");
        }
    }
}

internal sealed class ResourceHandler(Func<HttpRequestMessage, HttpResponseMessage> respond)
    : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken
    ) => Task.FromResult(respond(request));
}
