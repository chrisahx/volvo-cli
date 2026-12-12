# Server-side Core SDK

`Volvo.Core` has no runtime package dependencies and no CLI, SQLite, vault or
ASP.NET dependency. Pack it with `dotnet pack src/Volvo.Core -c Release`.
The independently packed consumer is checked by `scripts/verify-core-package.py`.

Construct `VolvoClient(HttpClient, IVolvoTokenProvider, apiKey)` and call explicit
async GET methods. The host owns the HttpClient and token-provider lifetimes.
Core never writes files, launches a browser, or logs requests.

SDK hosts control the scopes supplied to `VolvoAuthClient.BeginAuthorization`.
The CLI's fixed full approved-scope login policy does not supply defaults or force
that scope set on SDK consumers. Request only the approved scopes your host needs.

Every read returns `VolvoRead<T>`:
- `Data`: typed energy/capability/vehicle/location models and Connected Vehicle
  signal groups with named `ResourceValue` fields. Only wire endpoints with
  envelopes return `ResourceEnvelope<T>`.
- `Source`: owned `JsonElement` containing the exact source object. Use this for
  missing-versus-explicit-null distinctions, including top-level optional fields.
- `FetchedAt`: local receipt time, not measurement freshness.

`ResourceValue.Value` is a `JsonElement`: Undefined means absent, Null means
explicit null, string enums are open-ended, and numbers remain numbers. Optional
DTO fields are nullable; unknown object properties are retained in extension data.
Source timestamp strings are preserved rather than treating missing time as fresh.
No fixed session lifetime, fuel type, capability or vehicle support is assumed.

Use a dedicated HttpClient with redirects **disabled**, no shared Authorization,
VCC, cookie or client-secret default headers, normal TLS validation, and a finite
timeout. Core adds per-request bearer/VCC headers only for the fixed Volvo API
host. It never follows returned links. Resource bodies are capped at 2 MiB and
complete reads have a 30-second deadline (including token acquisition and bodies).
Use cancellation to impose a shorter host/UI deadline.

`VolvoApiException` contains a stable safe code, optional HTTP status,
validated W3C traceparent request ID and Retry-After; no raw body or inner network
exception. Do not retry OAuth exchanges/refresh after ambiguous failure. Implement
rejection-aware renewal so parallel processes do not consume the same refresh token.
Core has a single four-request GET budget; avoid stacking another retry handler.

## Blazor Server example

Use **server-side** interactive rendering only. Register a user-scoped host
implementation of `IVolvoTokenProvider` that securely loads/refreshes the current
user's grant. Never register one user's token provider as a singleton. The CLI's
internal SQLite store is not a multi-user server credential store.

In the server composition root (after registering your token provider):

```csharp
using Volvo.Core;

builder.Services.AddHttpClient("Volvo", http =>
    http.Timeout = TimeSpan.FromSeconds(30))
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
    });
builder.Services.AddScoped(sp => new VolvoClient(
    sp.GetRequiredService<IHttpClientFactory>().CreateClient("Volvo"),
    sp.GetRequiredService<IVolvoTokenProvider>(),
    sp.GetRequiredService<IConfiguration>()["Volvo:ApiKey"]
        ?? throw new InvalidOperationException("Configure the server VCC key.")));
```

Keep app secrets/API keys in the server's secret configuration, not checked-in
appsettings or rendered HTML. Your host separately orchestrates `VolvoAuthClient`
authorization and encrypted persistence. Request only the approved scopes listed
in [commands.md](commands.md), and bind each grant/vehicle selection to its owner.

A server-only component can inject `VolvoClient` and run:

```csharp
var result = await client.GetEnergyStateAsync(authorizedVin, cancellationToken);
var battery = result.Data.BatteryChargeLevel;
// Check status, Value.ValueKind, source UpdatedAt and permission before display/use.
```

Derive `authorizedVin` from the authenticated user's authorized vehicles, not an
unvalidated cross-user request parameter. Handle sanitized exceptions without
logging grants or identifiable telemetry. Dispose/cancel UI work when appropriate.
Blazor WebAssembly must call a server backend: never send confidential app secrets,
refresh tokens or a saved CLI database to the browser. ID tokens are not API tokens
and these telemetry primitives do not implement OIDC user authentication.
