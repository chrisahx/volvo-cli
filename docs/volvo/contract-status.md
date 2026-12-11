# Volvo contract gate

**Status: not verified.** No portal specifications, credentials or sanitized owner-run
responses were available during implementation. The research file is a design input,
not an authoritative contract. No live Volvo calls have been made.

Do not remove the CLI's `contract_verification_required` gate merely because offline
tests pass. Those tests prove local behavior against synthetic inputs, not Volvo compatibility.

## Owner verification checklist

- [ ] Obtain current Energy v2, Location v1 and Connected Vehicle v2 specifications.
      Save only redistributable, non-secret material here; document restricted contracts
      without copying them.
- [ ] Verify publication, application terms, approved read scopes, client registration,
      and token endpoint client authentication (Basic or Post). BYO registration only;
      never embed a shared secret or VCC API key.
- [ ] Verify exact `https://localhost:8443/callback` registration and acceptance.
- [ ] Check discovery issuer, trusted HTTPS endpoint host and PKCE S256.
- [ ] Verify response envelopes, capability names, pagination, units, timestamps and errors.
- [ ] Owner runs read-only browser consent, refresh/rotation, manual or tunneled callback,
      and a read from each API family without disclosing credentials or identifiable fixtures.

## Protocol assumptions, not claims

Core pins discovery to `https://auth.volvocars.com/realms/volvocars` and trusts only
default-port HTTPS endpoints under that issuer path on `auth.volvocars.com`.
The legacy identity service is not used. Only the planned localhost redirect is
accepted. Discovery must advertise S256. Authentication method is explicit, never
guessed. Scopes are caller-supplied approved values; `offline_access` is not implicit.

Token parsing currently supports OAuth `access_token`, `token_type: Bearer`,
integer positive `expires_in`, optional `refresh_token`, optional integer
`refresh_expires_in`, and optional space-delimited `scope`. Unknown properties
(including ID tokens) are ignored. Missing expiry is rejected; missing scope and
refresh token are preserved during local refresh. Zero refresh lifetime is treated
as unknown, never as a community-observed hardcoded lifetime. These details still
require owner verification.

## Remaining implementation, after the gate

- Trusted-certificate Kestrel loopback listener, browser launch, bounded transaction
  lifetime, no-echo manual completion and secret prompting/environment intake.
  Core callback validation exists; a working CLI browser flow does not.
- Resource transport, safe bounded GET retries, one retry after rejection, verified
  DTOs and all vehicle/selection/telemetry/report commands. No guessed wire DTOs or
  generic endpoint framework have been added.
- Six native builds and archives, reviewed third-party notices, installer and
  independent protected release workflows. CI currently includes three OS test
  jobs and one Linux x64 standalone/no-.NET smoke job, not six verified platforms.
- Blazor server integration example once the resource client exists. Browser-side
  confidential credentials and refresh-token storage remain unsupported.
- Live Debian persistence with a real unavailable Secret Service, real certificate
  and callback behavior, and owner-approved release readiness.

No tags, releases or NuGet publication are authorized by this implementation.
