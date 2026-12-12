using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Volvo.Core;

/// <summary>One read with its exact wire representation and local fetch time.</summary>
public sealed record VolvoRead<T>(T Data, JsonElement Source, DateTimeOffset FetchedAt);

internal sealed class VolvoTransport(HttpClient http, IVolvoTokenProvider tokens, string apiKey)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private const int MaximumBodyBytes = 2 * 1024 * 1024;

    internal async Task<VolvoRead<T>> GetAsync<T>(string path, CancellationToken ct)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(30));
        try
        {
            return await SendAsync<T>(path, deadline.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new VolvoApiException(null, "request_timeout");
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        {
            throw new VolvoApiException(null, "network_error");
        }
        catch (JsonException)
        {
            throw new VolvoApiException(null, "invalid_response");
        }
    }

    private async Task<VolvoRead<T>> SendAsync<T>(string path, CancellationToken ct)
    {
        var started = Stopwatch.GetTimestamp();
        var token = await tokens.GetAccessTokenAsync(ct);
        var renewed = false;
        // Shared budget for transient failures AND the single rejection-aware renewal.
        for (var attempt = 0; attempt < 4; attempt++)
        {
            HttpResponseMessage response;
            try
            {
                response = await SendOnceAsync(path, token, ct);
            }
            catch (HttpRequestException) when (attempt < 3)
            {
                await Task.Delay(Backoff(attempt), ct);
                continue;
            }
            using (response)
            {
                if (response.IsSuccessStatusCode)
                    return await ReadAsync<T>(response, ct);
                if (response.StatusCode == HttpStatusCode.Unauthorized && !renewed && attempt < 3)
                {
                    token = await tokens.RenewAccessTokenAsync(token, ct);
                    renewed = true;
                    continue;
                }
                var retryAfter = RetryAfter(response);
                if (IsTransient(response.StatusCode) && attempt < 3)
                {
                    var delay = retryAfter ?? Backoff(attempt);
                    // A delay beyond our deadline cannot be honored by a retry. Return guidance
                    // immediately rather than sleeping until the deadline and hiding the 429/503.
                    if (delay >= TimeSpan.FromSeconds(30) - Stopwatch.GetElapsedTime(started))
                        throw Failure(response, retryAfter);
                    await Task.Delay(delay, ct);
                    continue;
                }
                throw Failure(response, retryAfter);
            }
        }
        throw new VolvoApiException(null, "retry_exhausted");
    }

    private async Task<HttpResponseMessage> SendOnceAsync(
        string path,
        string token,
        CancellationToken ct
    )
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            "https://api.volvocars.com/" + path
        );
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Add("vcc-api-key", apiKey);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        return await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
    }

    private static async Task<VolvoRead<T>> ReadAsync<T>(
        HttpResponseMessage response,
        CancellationToken ct
    )
    {
        var bytes = await ReadBodyAsync(response, ct);
        using var document = JsonDocument.Parse(bytes);
        var source = document.RootElement;
        if (source.ValueKind != JsonValueKind.Object || source.TryGetProperty("error", out _))
            throw new VolvoApiException(response.StatusCode, "invalid_response");
        var data = source.Deserialize<T>(Json)
            ?? throw new VolvoApiException(response.StatusCode, "invalid_response");
        return new(data, source.Clone(), DateTimeOffset.UtcNow);
    }

    private static async Task<byte[]> ReadBodyAsync(
        HttpResponseMessage response,
        CancellationToken ct
    )
    {
        if (response.Content.Headers.ContentLength > MaximumBodyBytes)
            throw new VolvoApiException(response.StatusCode, "response_too_large");
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var body = new MemoryStream();
        var buffer = new byte[8192];
        int count;
        while ((count = await stream.ReadAsync(buffer, ct)) != 0)
        {
            if (body.Length + count > MaximumBodyBytes)
                throw new VolvoApiException(response.StatusCode, "response_too_large");
            body.Write(buffer, 0, count);
        }
        return body.ToArray();
    }

    private static bool IsTransient(HttpStatusCode code) =>
        code
            is HttpStatusCode.TooManyRequests
                or HttpStatusCode.RequestTimeout
                or HttpStatusCode.InternalServerError
                or HttpStatusCode.BadGateway
                or HttpStatusCode.ServiceUnavailable
                or HttpStatusCode.GatewayTimeout;

    private static TimeSpan Backoff(int attempt) =>
        TimeSpan.FromMilliseconds(200 * (1 << attempt) + Random.Shared.Next(100));

    private static TimeSpan? RetryAfter(HttpResponseMessage response)
    {
        var value = response.Headers.RetryAfter;
        var delay = value?.Delta ?? (value?.Date - DateTimeOffset.UtcNow);
        return delay is null ? null
            : delay < TimeSpan.Zero ? TimeSpan.Zero
            : delay;
    }

    private static VolvoApiException Failure(HttpResponseMessage response, TimeSpan? retryAfter)
    {
        var code = response.StatusCode switch
        {
            HttpStatusCode.Unauthorized => "login_required",
            HttpStatusCode.Forbidden => "permission_denied",
            HttpStatusCode.NotFound => "resource_not_found",
            HttpStatusCode.TooManyRequests => "rate_limited",
            _ => "api_error",
        };
        // Do not copy arbitrary provider error text or headers into diagnostics.
        return new(response.StatusCode, code, RequestId(response), retryAfter);
    }

    private static string? RequestId(HttpResponseMessage response)
    {
        if (!response.Headers.TryGetValues("traceparent", out var values))
            return null;
        var value = values.FirstOrDefault();
        return
            value is not null
            && Regex.IsMatch(value, "\\A00-[a-f0-9]{32}-[a-f0-9]{16}-[a-f0-9]{2}\\z")
            ? value
            : null;
    }
}
