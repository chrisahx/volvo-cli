using System.Net;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Volvo.Core;

namespace Volvo.Cli.Auth;

internal interface ICallbackReceiver : IAsyncDisposable
{
    Task<Uri> WaitAsync(CancellationToken ct);
}

internal interface ILoginCallbackHost
{
    Task<ICallbackReceiver> StartAsync(OAuthTransaction transaction, CancellationToken ct);
}

internal sealed class HttpsCallbackHost(
    Func<string, string?> environment,
    ILoginInteraction interaction
) : ILoginCallbackHost
{
    public async Task<ICallbackReceiver> StartAsync(
        OAuthTransaction transaction,
        CancellationToken ct
    )
    {
        var certificate = await CallbackCertificate.LoadAsync(environment, interaction, ct);
        return await LoopbackCallback.StartAsync(transaction, certificate, ct);
    }
}

// Owns the supplied certificate, including on startup failure. No request/access logging.
internal sealed class LoopbackCallback : ICallbackReceiver
{
    private readonly TaskCompletionSource<Uri> _completion = new(
        TaskCreationOptions.RunContinuationsAsynchronously
    );
    private readonly OAuthTransaction _transaction;
    private readonly X509Certificate2 _certificate;
    private readonly WebApplication _app;
    private int _received;
    private int _disposed;
    internal IEnumerable<string> Addresses => _app.Urls;

    private LoopbackCallback(OAuthTransaction transaction, X509Certificate2 certificate)
    {
        _transaction = transaction;
        _certificate = certificate;
        var builder = WebApplication.CreateSlimBuilder(
            new WebApplicationOptions
            {
                Args = Array.Empty<string>(),
                ApplicationName = typeof(LoopbackCallback).Assembly.GetName().Name,
                EnvironmentName = Environments.Production,
            }
        );
        // Never inherit appsettings/environment Kestrel endpoints, URLs, logging or proxy configuration.
        builder.Configuration.Sources.Clear();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(server =>
        {
            server.AddServerHeader = false;
            server.Limits.MaxRequestBodySize = 0;
            server.Limits.MaxRequestLineSize = 20 * 1024;
            server.Limits.MaxRequestHeadersTotalSize = 8 * 1024;
            server.Limits.RequestHeadersTimeout = TimeSpan.FromSeconds(5);
            server.Limits.KeepAliveTimeout = TimeSpan.FromSeconds(5);
            server.ListenLocalhost(8443, listener => listener.UseHttps(certificate));
        });
        _app = builder.Build();
        _app.Run(HandleAsync);
    }

    internal static async Task<LoopbackCallback> StartAsync(
        OAuthTransaction transaction,
        X509Certificate2 certificate,
        CancellationToken ct
    )
    {
        LoopbackCallback? receiver = null;
        try
        {
            receiver = new LoopbackCallback(transaction, certificate);
            await receiver._app.StartAsync(ct);
            return receiver;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            if (receiver is not null)
                await receiver.DisposeAsync();
            else
                certificate.Dispose();
            throw new AuthFlowException(
                "callback_listener_unavailable",
                "Could not start HTTPS on localhost:8443. Check that the port is free and the certificate/private key is usable. No HTTP or public callback fallback is used."
            );
        }
        catch
        {
            if (receiver is not null)
                await receiver.DisposeAsync();
            else
                certificate.Dispose();
            throw;
        }
    }

    public Task<Uri> WaitAsync(CancellationToken ct) => _completion.Task.WaitAsync(ct);

    private async Task HandleAsync(HttpContext context)
    {
        SetPrivateHeaders(context.Response);
        if (!ValidRequest(context.Request))
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.Response.WriteAsync("Invalid authorization callback.");
            return;
        }
        Uri callback;
        try
        {
            callback = new Uri(context.Request.GetEncodedUrl());
            _transaction.ValidateCallback(callback);
        }
        catch (Exception ex) when (ex is VolvoApiException or UriFormatException)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.Response.WriteAsync("Invalid authorization callback.");
            return;
        }
        if (Interlocked.CompareExchange(ref _received, 1, 0) != 0)
        {
            context.Response.StatusCode = StatusCodes.Status409Conflict;
            await context.Response.WriteAsync("Authorization callback already received.");
            return;
        }
        try
        {
            await context.Response.WriteAsync(
                "Authorization response received. You can close this tab."
            );
            await context.Response.CompleteAsync();
        }
        finally
        {
            _completion.TrySetResult(callback);
        }
    }

    private static bool ValidRequest(HttpRequest request) =>
        HttpMethods.IsGet(request.Method)
        && request.IsHttps
        && string.Equals(request.Host.Value, "localhost:8443", StringComparison.OrdinalIgnoreCase)
        && request.PathBase == PathString.Empty
        && request.Path == "/callback";

    private static void SetPrivateHeaders(HttpResponse response)
    {
        response.ContentType = "text/plain; charset=utf-8";
        response.Headers.CacheControl = "no-store";
        response.Headers.Pragma = "no-cache";
        response.Headers["Referrer-Policy"] = "no-referrer";
        response.Headers["Content-Security-Policy"] = "default-src 'none'; frame-ancestors 'none'";
        response.Headers.XContentTypeOptions = "nosniff";
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;
        _completion.TrySetCanceled();
        try
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            try
            {
                await _app.StopAsync(deadline.Token);
            }
            catch (OperationCanceledException) when (deadline.IsCancellationRequested) { }
        }
        finally
        {
            try
            {
                await _app.DisposeAsync();
            }
            finally
            {
                _certificate.Dispose();
            }
        }
    }
}
