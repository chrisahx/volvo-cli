# Volvo contract status

## Authentication: contract documented, live validation pending

The owner confirmed a published app, locally held OAuth client ID/secret and VCC API
key, registered `https://localhost:8443/callback`, and the scope list used in
`LoginConfiguration`. Every CLI login mode now requests that complete list,
including location and GET-only command discovery/accessibility, with no
`offline_access` or unlisted scopes. `VOLVO_SCOPES` is obsolete and ignored.
Existing sessions need one new `volvo auth login`; environment changes and refresh
cannot add consent. Only actual returned grants are persisted; absent metadata is
unknown. Location stays opt-in for aggregated reports; SDK hosts control scopes.
No credential values were supplied or committed.

The owner supplied the current
[Volvo authorization documentation](https://developer.volvocars.com/apis/docs/authorisation/)
after this environment received HTTP 403. The following contract facts were
recorded from that excerpt, not inferred from offline tests:

- New issuer: `https://auth.volvocars.com/realms/volvocars`.
- Discovery: issuer + `/.well-known/openid-configuration`.
- Authorization: issuer + `/protocol/openid-connect/auth`.
- Token exchange and refresh: issuer + `/protocol/openid-connect/token`.
- Authorization code, state, PKCE S256 (required for newly published apps).
- Token endpoint: form-encoded request body and HTTP Basic client ID/secret.
- Refresh uses client authentication but no PKCE verifier; rotation is enabled by
  default. “Remember me” affects grant duration; eventual reauthentication is required.
- Documented token fields: `access_token`, `refresh_token`, `token_type: Bearer`,
  `expires_in` in seconds. No implicit `offline_access` requirement was documented.

The official GitHub OAuth sample still used the old issuer when reviewed. We follow
the owner's current documentation, not that stale endpoint. The old identity
service is not implemented.

Core requires discovery to advertise S256 and restricts endpoints to default-port
HTTPS on the pinned issuer host/path. Tokens may also include optional returned
scope and refresh expiry metadata; these optional extensions and real provider
responses still need owner validation. Zero refresh lifetime means unknown, not a
hardcoded or guaranteed grant lifetime. ID tokens are ignored, never used as API
access tokens or as proof of user identity.

The CLI's blanket authentication gate has been removed on the basis of the supplied
contract. Browser, manual and tunneled HTTPS login plus unattended refresh are now
implemented. See [authentication setup and acceptance checks](../authentication.md).
**No live Volvo calls have been made during implementation.** Real consent,
callback acceptance, grant availability/rotation and Debian persistence with actual
OS services must still be validated by the owner.

BYO app registration only: never embed a shared confidential secret or VCC API key.
A published personal app is not approval for operating a shared public integration;
application terms/public distribution remain a separate owner responsibility.

## Vehicle APIs: owner-supplied specification contracts implemented

The three portal URLs returned HTTP 403 here. The owner supplied these non-secret
exports at repository root; implementation uses their schemas, not the research:

- `connected-vehicle-c3-specification.json`: Connected Vehicle v2, server
  `https://api.volvocars.com/connected-vehicle/v2`.
- `energy-api-specification.json`: Energy v2, server
  `https://api.volvocars.com/energy/v2`.
- `location-specification.json`: Location 1.0, server
  `https://api.volvocars.com/location` plus `/v1/...` paths.

Connected Vehicle list uses `data`; details, doors, windows, odometer, fuel,
engine diagnostics/status, workshop diagnostics, brakes and warnings are direct
objects. Tyres/statistics/commands use `status/operationId/data`; command
accessibility has `data.availabilityStatus`. The models do not invent one shared
envelope. The vehicle-list export declares no pagination parameters or continuation
links; the client makes one list GET, without guessing a pagination protocol.

Energy state is direct per-field OK/ERROR results, retaining `NOT_SUPPORTED`,
source units and `updatedAt`. Capabilities use `chargingSystemStatus`; state uses
`chargingStatus`. Location is a `data` GeoJSON feature with longitude-first
coordinates; arbitrary properties are retained but no fixed timestamp is invented.
Source timestamp strings, unknown enum values, optional/null fields and unknown
properties survive. `VolvoRead<T>.Source` retains exact missing/null distinctions.

The approved-scope map is documented in [commands.md](../commands.md). The exports
lack complete OAuth security declarations: endpoint mapping follows the owner's
scope list conservatively, with both door and lock scopes for the shared read.
Read-only command discovery/accessibility are included; action endpoints and VOC
subscription are excluded. There is no Connected Vehicle battery-level GET in the
supplied export; battery/charging share Energy state. A granted scope alone does
not promise support for a particular VIN or current permissions.

Implementation: read-only Core transport/client/models, per-request headers,
bounded GET retry/renewal, persisted account-bound selection, read commands,
partial reports, and Blazor Server documentation are delivered. Six matching-RID
builds, archive/notices generation, safe Unix installer and separate protected
CLI/Core releases are configured. See [releases.md](../releases.md).

Remaining owner gates:

- [ ] Validate actual login/callback and refresh/rotation/lifetime against Volvo.
- [ ] Read-only validation for each API family, actual VIN capabilities and scopes,
      without disclosing secrets or identifiable fixtures.
- [ ] Headless Debian persistence without Secret Service using real credentials;
      actual native-vault/certificate/terminal behavior on supported platforms.
- [ ] Run all six native CI builds/smoke tests and review platform notices. Only
      Linux x64 can be executed in this development environment.
- [ ] Confirm redistribution/application terms and configure protected release
      reviewers; approve versions/publication. Supplied exports are owner-provided
      reference inputs, not evidence of blanket rights to republish portal material.

No tags, releases or NuGet publication are authorized by this implementation.
