using System.Net;

namespace Volvo.Core;

/// <summary>Contains no provider response body, authorization code or credentials.</summary>
public sealed class VolvoApiException(
    HttpStatusCode? statusCode,
    string errorCode,
    string? requestId = null,
    TimeSpan? retryAfter = null
) : Exception("The Volvo request failed (" + errorCode + ").")
{
    public HttpStatusCode? StatusCode { get; } = statusCode;
    public string ErrorCode { get; } = errorCode;
    public string? RequestId { get; } = requestId;
    public TimeSpan? RetryAfter { get; } = retryAfter;
}
