using System.Text.Json;

namespace Volvo.Core;

internal static class OAuthResponse
{
    internal static async Task<HttpResponseMessage> SendAsync(
        HttpClient http,
        HttpRequestMessage request,
        CancellationToken ct
    )
    {
        try
        {
            return await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        }
        catch (HttpRequestException)
        {
            throw new VolvoApiException(null, "network_failure");
        }
    }

    internal static async Task<JsonDocument> ReadAsync(
        HttpResponseMessage response,
        CancellationToken ct
    )
    {
        var bytes = await ReadBoundedAsync(response, ct);
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(bytes);
        }
        catch (JsonException)
        {
            throw Failure(response, "invalid_response");
        }
        if (response.IsSuccessStatusCode)
            return document;
        using (document)
            throw Failure(
                response,
                SafeErrorCode(OAuthTokenResponse.Text(document.RootElement, "error"))
            );
    }

    private static string SafeErrorCode(string? code) =>
        code switch
        {
            "invalid_grant" or "invalid_client" or "access_denied" or "invalid_scope" => code,
            _ => "oauth_failed",
        };

    private static VolvoApiException Failure(HttpResponseMessage response, string code)
    {
        var retry = response.Headers.RetryAfter;
        var delay = retry?.Delta ?? (retry?.Date - DateTimeOffset.UtcNow);
        if (delay < TimeSpan.Zero)
            delay = TimeSpan.Zero;
        return new VolvoApiException(response.StatusCode, code, retryAfter: delay);
    }

    private static async Task<byte[]> ReadBoundedAsync(
        HttpResponseMessage response,
        CancellationToken ct
    )
    {
        const int limit = 65536;
        using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var memory = new MemoryStream();
        var buffer = new byte[4096];
        int count;
        while ((count = await stream.ReadAsync(buffer, ct)) != 0)
        {
            if (memory.Length + count > limit)
                throw Failure(response, "response_too_large");
            memory.Write(buffer, 0, count);
        }
        return memory.ToArray();
    }
}
