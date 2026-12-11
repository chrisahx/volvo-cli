namespace Volvo.Core;

/// <summary>The host supplies and persists tokens; Core never owns local storage.</summary>
public interface IVolvoTokenProvider
{
    ValueTask<string> GetAccessTokenAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Renew after a 401 only if rejectedAccessToken is still current.
    /// Return a newer saved token instead if another caller already renewed it.
    /// Fixed-token providers should throw when renewal is unavailable.
    /// </summary>
    ValueTask<string> RenewAccessTokenAsync(
        string rejectedAccessToken,
        CancellationToken cancellationToken = default
    );
}
