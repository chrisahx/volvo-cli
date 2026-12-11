DEVELOPER REFERENCE / PERSONAL VEHICLE TELEMETRY

**Volvo XC40  
Connected vehicle APIs**

Endpoint catalogue, authentication, response schemas and implementation strategy

Research date: 11 December 2026 | Revision 2: published-app CLI authentication | Scope: read-only access to an owner-authorised XC40 in Denmark

## Executive summary

The official cloud REST interfaces are a viable foundation for a personal vehicle dashboard. Use Energy v2 for charging telemetry, Location v1 for the last parked position, and Connected Vehicle v2 for vehicle identity, access state, mileage and maintenance. Actual availability is VIN-dependent. \[1–5, 8–12\]

| **API**           | **Primary use**                                                      | **Recommended version** |
|-------------------|----------------------------------------------------------------------|-------------------------|
| Energy            | Battery, range, charger and target                                   | v2                      |
| Location          | Last known coordinates and heading                                   | v1                      |
| Connected Vehicle | VIN, specifications, locks, doors, windows, odometer, tyres, service | v2                      |

## Key decisions and constraints

• Implement the published `volvo-cli` application using the new Volvo ID authorization code flow with PKCE S256 and the exact redirect URI `https://localhost:8443/callback`. Temporary test tokens are optional diagnostic tools only.

• Use the new Volvo ID identity service. A migration is underway; old credentials are reportedly due to stop working on 31 January 2027. \[6, 7\]

• Do not expect live GPS, instantaneous telemetry or numerical tyre pressure. Charging power is reported in watts where supported; convert to kW.

• The exact XC40 model year and powertrain are unknown. Treat all vehicle-specific fields as conditional until a real VIN capability check.

## Reading guide

02 Energy endpoints • 03 Location and vehicle identity • 04 Connected Vehicle endpoint catalogue • 05 Authentication setup • 06 OAuth implementation • 07 Polling, errors and validation • 08 Sources and confidence.

Evidence note: Some official pages required sign-in during research. Exact fields and scope mappings were cross-checked against working integrations and community references, not a live XC40. See section 08. The chosen CLI redirect URI is a design decision, not a confirmed live registration.

02 / ENERGY API V2

# Battery and charging

Base: https://api.volvocars.com/energy/v2/vehicles/{vin} \| GET only for the reads below. \[2, 3, 8, 9, 10\]

| **Suffix**        | **Scope (plus openid)** | **Purpose**                                                                              |
|-------------------|-------------------------|------------------------------------------------------------------------------------------|
| /capabilities     | energy:capability:read  | Discover supported fields before reading.                                                |
| /state            | energy:state:read       | Fetch latest available charging and battery values.                                      |
| /voc-subscription | Check portal            | Premium Volvo subscription status; newer v2.1 addition. Exact scope/schema not verified. |

## State response field dictionary

| **JSON key**                                    | **Unit / type** | **Meaning**                                                    |
|-------------------------------------------------|-----------------|----------------------------------------------------------------|
| batteryChargeLevel                              | percentage      | High-voltage battery state of charge.                          |
| electricRange                                   | km              | Estimated remaining electric driving range.                    |
| chargerConnectionStatus                         | enum            | Cable/charger connection; e.g. CONNECTED, DISCONNECTED, FAULT. |
| chargingStatus                                  | enum            | Charging phase; e.g. CHARGING, IDLE, DONE, SCHEDULED, ERROR.   |
| chargingType                                    | enum            | AC, DC or NONE; accept unknown values.                         |
| chargerPowerStatus                              | enum            | Whether charger is supplying power; enum may vary.             |
| estimatedChargingTimeToTargetBatteryChargeLevel | minutes         | Estimated time until configured target SoC.                    |
| targetBatteryChargeLevel                        | percentage      | Configured charging target.                                    |
| chargingCurrentLimit                            | ampere          | Configured current limit, not measured current.                |
| chargingPower                                   | watts           | Reported charging power; divide by 1000 for kW.                |

## Capability gating and parsing

Capabilities returns getEnergyState.isSupported and per-property isSupported flags. Community references show chargingSystemStatus in capabilities versus chargingStatus in state; check both against the current specification. \[8, 9\]

> GET .../state (illustrative partial response)  
> {"batteryChargeLevel":{"status":"OK","value":78,"unit":"percentage",  
> "updatedAt":"2026-12-11T08:30:00Z"},  
> "chargingPower":{"status":"OK","value":7200,"unit":"watts"}}

Energy v2 has a top-level field map. Handle ERROR, NOT_SUPPORTED, PROPERTY_NOT_FOUND, missing keys and null values individually; never treat unknown as zero. Energy v1 was retired on 20 February 2026. \[3, 8, 10\]

03 / LOCATION & IDENTITY

# Position and car discovery

## Location API v1

> GET https://api.volvocars.com/location/v1/vehicles/{vin}/location  
> Scopes: openid location:read

Returns a GeoJSON-style point wrapped in data. Volvo documents location updates at the end of a journey, not continuous tracking. EMEA production access includes Denmark. \[4, 5, 8, 10\]

> {"data":{"type":"Feature",  
> "geometry":{"type":"Point","coordinates":\[10.01,57.01,12.0\]},  
> "properties":{"heading":"129","timestamp":"2026-12-11T08:00:00Z"}}}

| **Response path (within data)** | **Interpretation**                              |
|---------------------------------|-------------------------------------------------|
| geometry.coordinates\[0\]       | Longitude, decimal degrees (east positive).     |
| geometry.coordinates\[1\]       | Latitude, decimal degrees (north positive).     |
| geometry.coordinates\[2\]       | Altitude, when provided; metres convention.     |
| properties.heading              | Direction in degrees; may arrive as a string.   |
| properties.timestamp            | Time of last position fix, not HTTP fetch time. |

Coordinates above are fictional. Store longitude and latitude separately and display “last known location” with its timestamp. Do not infer motion or current heading from a stale position.

## Connected Vehicle v2: discover VIN and specifications

> GET https://api.volvocars.com/connected-vehicle/v2/vehicles  
> GET https://api.volvocars.com/connected-vehicle/v2/vehicles/{vin}  
> Scopes: openid conve:vehicle_relation

The collection provides linked VINs in data\[\].vin. The VIN-specific response contains model and configuration metadata in data. \[1\]

| **Fields**                                        | **Meaning**                                                                                       |
|---------------------------------------------------|---------------------------------------------------------------------------------------------------|
| vin, modelYear, gearbox, fuelType, externalColour | Identity, year, transmission, powertrain and colour.                                              |
| batteryCapacityKWH                                | Nominal battery capacity where available; not battery health.                                     |
| descriptions.model, descriptions.steering         | Model label and steering configuration.                                                           |
| specifications.\*                                 | Engine cc/kW, first registration, curb/gross weight, seats, drive type, plate (market-dependent). |
| images.exteriorImageUrl, images.internalImageUrl  | Time-limited vehicle image links; do not cache long-term.                                         |

For a new integration, discover all VINs and let the owner select one. Check fuelType before enabling EV-specific data.

04 / CONNECTED VEHICLE API V2

# Status, statistics and diagnostics

Base: https://api.volvocars.com/connected-vehicle/v2/vehicles/{vin}. All rows are GET requests; scope names below omit the common openid and conve: prefix. Exact fields vary by vehicle. \[1, 8–12\]

| **Suffix**             | **Scope(s) after conve:**         | **Response data / field examples**                                                                               |
|------------------------|-----------------------------------|------------------------------------------------------------------------------------------------------------------|
| /odometer              | odometer_status                   | odometer: total distance, km.                                                                                    |
| /doors                 | doors_status, lock_status         | centralLock; frontLeftDoor, frontRightDoor, rearLeftDoor, rearRightDoor, hood, tailGate, tankLid.                |
| /windows               | windows_status                    | frontLeftWindow, frontRightWindow, rearLeftWindow, rearRightWindow; sunroof where supported.                     |
| /tyres                 | tyre_status                       | frontLeft, frontRight, rearLeft, rearRight: pressure warning states, not PSI/bar.                                |
| /diagnostics           | diagnostics_workshop              | serviceWarning, serviceTrigger, distanceToService, timeToService, engineHoursToService, washerFluidLevelWarning. |
| /warnings              | warnings                          | Exterior light and other applicable warnings; keys vary.                                                         |
| /engine-status         | engine_status                     | engineStatus: RUNNING or STOPPED where supported.                                                                |
| /fuel                  | fuel_status, battery_charge_level | fuelAmount (litres), batteryChargeLevel (%); alternate SoC source.                                               |
| /statistics            | trip_statistics                   | Trip meters, average speeds, energy/fuel consumption, distanceToEmptyBattery and distanceToEmptyTank.            |
| /engine                | diagnostics_engine_status         | engineCoolantLevelWarning, oilLevelWarning; powertrain-dependent.                                                |
| /brakes                | brake_status                      | brakeFluidLevelWarning.                                                                                          |
| /command-accessibility | command_accessibility             | availabilityStatus and possible unavailableReason.                                                               |
| /commands              | commands                          | Discover available remote actions; optional, not needed for read-only telemetry.                                 |

## Common connected-vehicle response

> {"data":{"odometer":{"value":42381,"unit":"km",  
> "timestamp":"2026-12-11T08:30:00Z"}}}

Lock: LOCKED/UNLOCKED/UNSPECIFIED. Door/window: OPEN/CLOSED/AJAR/UNSPECIFIED. Tyre examples: NO_WARNING, LOW_PRESSURE, VERY_LOW_PRESSURE, HIGH_PRESSURE. Unknown values must remain unknown. \[8–12\]

05 / AUTHENTICATION

# Published application setup — `volvo-cli`

This revision assumes a personal command-line tool, accessing the owner's XC40 in Denmark with read-only permissions. The user has created an API application and chosen the published-app OAuth approach. The intended redirect URI is `https://localhost:8443/callback`. Publication, scope approval and consent have not been independently confirmed.

## Required credentials

| Item | Purpose | Handling |
|---|---|---|
| VCC API Key – Primary | Application identity and API quota | Secret; send only to Volvo resource APIs as `vcc-api-key`. |
| VCC API Key – Secondary | Optional alternative key for rotation | Shares the application's quota, not an additional allowance. |
| OAuth client ID | Registered application identifier | Obtain after publishing; expect new `vid-dc-` or `vid-dcr-` prefix. |
| OAuth client secret | Client authentication at token endpoint | Secret; store locally, never embed in distributed binaries. |
| Registered redirect URI | Exact OAuth callback destination | `https://localhost:8443/callback` |
| Approved OAuth scopes | Permissions the application can request | Record exact granted scopes from the portal. |
| Access token | Owner-authorized bearer credential | Short-lived; generated after browser consent. |
| Refresh token | Renew access without browser interaction | Secret; replace atomically on rotation. |
| VIN | Vehicle identifier | Discover through vehicle list after login; treat as private data. |

A VCC API key alone does not grant access to vehicle data. OAuth consent is separately required. Publishing creates the OAuth client registration; it does not require releasing the CLI's source or binaries publicly. [9, 11]

## Publish the application in Volvo's portal

1. Sign in at https://developer.volvocars.com/ and open the existing `volvo-cli` API application.
2. Select **Publish**. The user's portal screenshot states that client credentials will be created for selected public scopes through dynamic client registration (DCR).
3. Enter your own name and contact email, and state that this is a private personal integration. Suggested purpose: "Read-only monitoring of my own Volvo XC40, including battery state, charging, location, mileage and diagnostics. Not for commercial or public distribution."
4. Select read permissions for Energy, Location and Connected Vehicle (scope list in section 06). Leave write/control permissions unchecked.
5. Register the exact redirect URI below. Confirm the summary and terms; follow any approval steps presented by the portal.
6. Save the generated client ID, client secret, and the primary VCC API key belonging to the same application in a local secret store. Record the approved scopes, redirect URI, and client authentication method separately as non-secret configuration.

```text
https://localhost:8443/callback
```

Home Assistant documents a similar publication procedure for custom application credentials, but its redirect address belongs to its own account-linking architecture. Do not use the Home Assistant callback for `volvo-cli`. openHAB documents HTTPS-only redirect registration and local/private callbacks. This supports the proposed CLI approach, but does not prove that the exact localhost URI has been accepted by this user's app. [9, 11]

## Local CLI configuration

Example `.env.example` (placeholders only; prefer OS keyring or equivalent for actual secrets):

```dotenv
VOLVO_API_KEY=
VOLVO_CLIENT_ID=
VOLVO_CLIENT_SECRET=
VOLVO_REDIRECT_URI=https://localhost:8443/callback
VOLVO_ISSUER=https://auth.volvocars.com/realms/volvocars
VOLVO_TOKEN_AUTH_METHOD=client_secret_basic
VOLVO_SCOPES="openid conve:vehicle_relation energy:capability:read energy:state:read location:read"
# Expand VOLVO_SCOPES with the approved read-only scopes from section 06.
# Quote the scope string if using a shell-compatible .env file.
```

For shell sourcing, write `VOLVO_SCOPES="openid ..."` with the actual space-separated list. `VOLVO_TOKEN_AUTH_METHOD` is the expected method based on community tests, not a substitute for checking your app registration. Do not commit real `.env` files, token caches, certificates' private keys or debug traces. Do not paste credentials, passwords, authorization codes or tokens into an AI conversation.

The client secret is appropriate for this single-owner local tool when Volvo provisions one, but a CLI distributed to others cannot guarantee confidentiality of an embedded secret. Revisit client type/registration before distributing it. [15]

## New identity service only

The new issuer and reported endpoint URLs are:

| Role | URL |
|---|---|
| Issuer | `https://auth.volvocars.com/realms/volvocars` |
| OIDC discovery | `https://auth.volvocars.com/realms/volvocars/.well-known/openid-configuration` |
| Authorization | `https://auth.volvocars.com/realms/volvocars/protocol/openid-connect/auth` |
| Token (exchange and refresh) | `https://auth.volvocars.com/realms/volvocars/protocol/openid-connect/token` |
| Resource API base | `https://api.volvocars.com` |

Use discovery at runtime to obtain endpoints, require the expected issuer, HTTPS and trusted endpoint host, and check PKCE S256 and the supported client-auth methods. Discovery describes server capabilities, not the exact permissions granted to a particular client. The user's coding agent reported successful discovery; this revision's web retrieval could not independently fetch the JSON. Save the non-secret discovery metadata locally for verification.

Community sources report a legacy `dc-` client retirement on 31 January 2027. Do not implement the previous `volvoid.eu.volvocars.com` authentication flow or reuse its tokens. New registrations and fresh consent are required for migration. The official announcement remains sign-in restricted. [6, 7, 9]

## Optional diagnostic mode: temporary test access tokens

The original report describes the portal's My Volvo car test-token feature: https://developer.volvocars.com/apis/docs/test-access-tokens/. If still offered in the signed-in portal, use it to test a specific API and inspect actual responses independently of your CLI's OAuth flow. This is not required for published-app login and does not prove refresh or consent works for your registered client. [2]

06 / OAUTH 2.0

# CLI authorization code flow with PKCE S256

## 1. Browser login and local HTTPS callback

```text
volvo-cli auth login
    -> start temporary loopback-only HTTPS listener on port 8443
    -> open default browser at Volvo authorization endpoint
    -> owner signs in at Volvo and consents to scopes
    -> browser navigates to https://localhost:8443/callback?code=...&state=...
    -> CLI validates callback and exchanges code using PKCE + client auth
    -> securely save tokens; close listener
volvo-cli battery / location / status
    -> load tokens; refresh if needed; call Volvo API with bearer + VCC key
```

The browser, not a Volvo server, connects to the callback. No public domain, public listener, port forwarding or permanent web server is required for local browser login. The callback is not needed during refresh.

Implementation requirements:

- Bind only to `127.0.0.1` and/or `::1`; never to `0.0.0.0` or a LAN interface. Make sure `localhost` resolves to an address the listener serves. Use the same computer for browser and CLI in automatic mode.
- Provide a locally trusted HTTPS certificate whose subject alternative name includes `localhost`. Use an existing local development CA or a tool such as mkcert, install its CA only on your own trusted development machine, and protect the private key. Never disable TLS verification for requests to Volvo. HTTPS cannot be implemented by a plain HTTP listener.
- Start listening before opening the browser; fail clearly if the port is occupied. Accept only the expected callback path and expected host; use a short timeout and shut down on completion or cancellation.
- Generate a cryptographically random `state` and PKCE verifier per login. Keep both in memory. Validate returned state before exchanging the code; reject missing/duplicate parameters, unexpected paths and unsolicited callbacks. Consume each valid authorization code once.
- Handle denial (`error=access_denied`) and other OAuth errors without displaying raw query strings. Disable HTTP access logs or redact them; return a minimal local success page, without third-party resources, with `Cache-Control: no-store` and `Referrer-Policy: no-referrer`.
- Launch the real default browser, not an embedded credential form. Do not ask for or store the user's Volvo ID password. Choose the Remember me option on the Volvo login page if offered and appropriate for the user's trusted device.
- Keep redirect scheme, host, port, path and any trailing slash identical across the portal, authorize request and token exchange. Do not silently fall back to HTTP or switch ports.

Optional headless mode: after starting an authorization transaction, allow the owner to open the authorization URL in a browser and enter the returned callback URL into the CLI via a local no-echo prompt. If the callback is deliberately unreachable, the browser may display a connection error; this approach is documented by openHAB [9]. Validate the exact callback destination and state before code exchange. Never ask the owner to paste it into chat, pass it as a shell argument or include it in logs. Prefer the trusted HTTPS listener on the local machine. This fallback needs live validation with Volvo.

RFC 8252 recommends external browsers and PKCE for native apps and normally allows HTTP loopback redirects; this design uses HTTPS because Volvo's registration is reported to reject HTTP. [9, 15]

## 2. Generate the authorization URL

Python example (protocol helper, not a complete CLI; TLS listener, secret retrieval and persistence must be implemented separately):

```python
import base64
import hashlib
import secrets
from urllib.parse import urlencode, urlsplit
import requests

ISSUER = "https://auth.volvocars.com/realms/volvocars"
CALLBACK = "https://localhost:8443/callback"


def discover():
    r = requests.get(
        ISSUER + "/.well-known/openid-configuration",
        timeout=30, allow_redirects=False,
    )
    if r.status_code != 200:
        raise RuntimeError("Discovery request failed")
    metadata = r.json()
    if metadata.get("issuer") != ISSUER:
        raise RuntimeError("Unexpected OAuth issuer")
    for key in ("authorization_endpoint", "token_endpoint"):
        u = urlsplit(metadata[key])
        if (u.scheme != "https" or u.netloc != "auth.volvocars.com"
                or u.fragment or u.username or u.password):
            raise RuntimeError("Unexpected OAuth endpoint")
    if "S256" not in metadata.get("code_challenge_methods_supported", []):
        raise RuntimeError("Check PKCE support before proceeding")
    if "client_secret_basic" not in metadata.get(
        "token_endpoint_auth_methods_supported", []
    ):
        raise RuntimeError("Check registered client authentication method")
    return metadata


def authorize_url(metadata, client_id, scopes):
    verifier = secrets.token_urlsafe(64)  # 86 URL-safe characters
    state = secrets.token_urlsafe(32)
    challenge = base64.urlsafe_b64encode(
        hashlib.sha256(verifier.encode("ascii")).digest()
    ).rstrip(b"=").decode("ascii")
    query = urlencode({
        "response_type": "code",
        "client_id": client_id,
        "redirect_uri": CALLBACK,
        "scope": " ".join(scopes),
        "state": state,
        "code_challenge": challenge,
        "code_challenge_method": "S256",
    })
    return metadata["authorization_endpoint"] + "?" + query, state, verifier
```

After starting the local HTTPS listener, open the returned URL using `webbrowser.open(url)` (or the equivalent in your language). Hold state and verifier locally until the callback has been validated. If the client uses an ID token for authentication, additionally implement full OIDC validation (issuer, audience, signature, expiry, nonce if sent); the telemetry client needs only the OAuth access token for resource calls.

## 3. Exchange the code and refresh the access token

The following assumes the app's registered authentication method is `client_secret_basic`. This was reported working for new `vid-dc-` and `vid-dcr-` clients [7]. Use the actual registered method if different; do not guess or silently fall back to legacy credentials.

HTTP contract (placeholders, not actual secrets):

```http
POST /realms/volvocars/protocol/openid-connect/token HTTP/1.1
Host: auth.volvocars.com
Authorization: Basic <encoded OAuth client credentials>
Content-Type: application/x-www-form-urlencoded

grant_type=authorization_code&code=CODE&redirect_uri=ENCODED_CALLBACK&code_verifier=VERIFIER
```

The form above is illustrative; construct it with a form encoder. Basic credentials are the OAuth client ID and secret, not the VCC API key or Volvo ID login. OAuth Basic authentication form-encodes each client credential before constructing the Basic header (RFC 6749 section 2.3.1). Do not duplicate the client ID or secret in the body when using Basic auth: community reports identify this as a cause of rejection. [7, 16]

```python
from urllib.parse import quote_plus


def token_request(metadata, client_id, secret, form):
    # Use only after confirming the app is registered for client_secret_basic.
    r = requests.post(
        metadata["token_endpoint"],
        auth=(quote_plus(client_id), quote_plus(secret)),
        data=form,
        headers={"Accept": "application/json"},
        timeout=30,
        allow_redirects=False,
    )
    if r.status_code != 200:
        # Production: classify OAuth error codes without logging response bodies.
        raise RuntimeError(f"Token request failed: HTTP {r.status_code}")
    return r.json()


def exchange_code(metadata, client_id, secret, code, verifier):
    # Invoke only after validating callback destination and state.
    return token_request(metadata, client_id, secret, {
        "grant_type": "authorization_code",
        "code": code,
        "redirect_uri": CALLBACK,
        "code_verifier": verifier,
    })


def refresh(metadata, client_id, secret, refresh_token):
    return token_request(metadata, client_id, secret, {
        "grant_type": "refresh_token",
        "refresh_token": refresh_token,
    })
```

Use the returned `access_token`, not `id_token`, as the resource API bearer. Do not attach the VCC key to OAuth requests. Validate token type, expiry and expected fields, and store the granted scope if supplied. Never print the token response.

## 4. Token lifecycle and CLI storage

| Field / behavior | Expected handling |
|---|---|
| `access_token`, `token_type` | Short-lived bearer access; require expected token type. |
| `expires_in` | Compute expiration from actual returned duration; refresh with a margin (e.g. 60 seconds). |
| `refresh_token` | Retain securely; if rotated, persist replacement before releasing refresh lock. If omitted on a successful refresh, retain the previous token. |
| `refresh_expires_in` | Use if supplied as a hint for reauthorization; not a guarantee of absolute session validity. |
| `scope` | Record actual granted permissions when returned; no scope expansion via refresh. |

Reports for the new service describe access tokens of 300 seconds, a roughly one-hour session cap without Remember me, and refresh access advertised as 7,776,000 seconds (90 days) with Remember me. These are community observations from November 2026, not a guarantee for this app. The custom-credential grant will eventually expire. [7, 9, 11]

Store tokens in an OS credential store or encrypted local storage with restrictive permissions. Include issuer/client identifier and expiry metadata, keep credentials out of logs, and serialize refreshes across concurrent CLI processes using a lock. Read the cache again after obtaining the lock; refresh only if still needed. Save rotated tokens atomically; an interrupted refresh or ambiguous network failure may require reauthorization. Do not retry a consumed authorization code or repeatedly retry `invalid_grant`.

On an API 401, attempt one refresh and repeat the GET once. If refresh is rejected or the grant expires, return an actionable error instructing the owner to run `volvo-cli auth login`. For ongoing collection, refresh while necessary and before known inactivity expiry; no browser is needed for routine refresh. An occasional interactive login is still required. For logout, remove local tokens and optionally revoke access via supported provider mechanisms after verifying their contract.

Suggested CLI surface (design, not existing commands):

```bash
volvo-cli auth login
volvo-cli auth status     # expiry/scopes only; no tokens
volvo-cli auth logout
volvo-cli vehicles
volvo-cli battery
volvo-cli charging
volvo-cli location
volvo-cli odometer
volvo-cli status --json
```

## 5. Read-only scope set

> openid conve:vehicle_relation energy:capability:read energy:state:read  
> location:read conve:odometer_status conve:doors_status conve:lock_status  
> conve:windows_status conve:tyre_status conve:diagnostics_workshop  
> conve:warnings conve:trip_statistics conve:engine_status  
> conve:fuel_status conve:battery_charge_level  
> conve:diagnostics_engine_status conve:brake_status  
> conve:command_accessibility

Select these read scopes if available in the portal; request only the subset actually approved for your app. `openid` is included in the authorization request even if it is implicit in the portal. Do not request `offline_access` merely because discovery advertises it: community tests report rejection for these applications [7]. Do not request lock/unlock or other action scopes. Reauthorize if scopes change; refresh tokens do not expand permissions.

07 / IMPLEMENTATION

# Collector design and validation

## First working requests

Use the access token from the authenticated CLI token manager. The following original snippet uses a temporary environment variable for illustration only; production code should obtain a fresh token from secure storage without requiring manual token entry.

> import os, requests  
> BASE = "https://api.volvocars.com"  
> HEADERS = {"Authorization": "Bearer " + os.environ\["VOLVO_TOKEN"\],  
> "vcc-api-key": os.environ\["VOLVO_API_KEY"\],  
> "Accept": "application/json"}  
> def get(path):  
> r = requests.get(BASE + path, headers=HEADERS, timeout=30)  
> r.raise_for_status()  
> return r.json()  
> vins = get("/connected-vehicle/v2/vehicles")\["data"\]  
> vin = os.environ\["VOLVO_VIN"\] \# choose from authorised VINs  
> energy = get(f"/energy/v2/vehicles/{vin}/state")  
> location = get(f"/location/v1/vehicles/{vin}/location")\["data"\]  
> odo = get(f"/connected-vehicle/v2/vehicles/{vin}/odometer")\["data"\]

## Suggested polling budget (one vehicle)

| **Resource group**             | **Interval**                           | **Calls/day** |
|--------------------------------|----------------------------------------|---------------|
| Energy state                   | 2 min while charging; 10 min otherwise | ≤720          |
| Doors, windows                 | 5 min each                             | 576           |
| Location, odometer, statistics | 15 min each                            | 288           |
| Tyres, diagnostics, warnings   | 60 min each                            | 72            |
| Identity, capabilities         | Daily each                             | 2             |
| Conservative upper estimate    | No retries or additional calls         | 1,658         |

Budget well below the reported 10,000 calls/day per app/API and 100 requests/min per Volvo ID/client. Confirm quota grouping in the portal. Use jitter and backoff; polling faster does not force the car to report. \[4, 11, 14\]

## Errors and resilient data storage

401: refresh once, then require login; 403: check key, VIN relation, scope, capability and consent; 404: check path/VIN or unavailable resource; 429: honor Retry-After or exponential backoff; 5xx/network: retry with capped backoff. On HTTP 200 still validate per-field errors. On invalid_grant, stop refresh loops and request reauthorization.

Store VIN, source API/endpoint, field, value, unit, source timestamp, fetched_at UTC, validity and raw response if needed. Deduplicate by field and source timestamp; use last-known values with age badges. Encrypt secrets and restrict GPS history retention; do not expose credentials or VIN/location in logs.

## Acceptance checklist and contract gate

Status at this revision: published-app configuration chosen; app registration, consent, refresh and vehicle endpoints not independently live-tested. Official developer pages still require sign-in in this research environment. The coding agent reported HTTP 403 for specification pages. Do not treat the endpoint catalogue as a verified OpenAPI contract.

- [ ] Confirm publication and new client ID prefix, registered callback, approved scopes and token endpoint authentication method in portal.
- [ ] Retrieve and save discovery metadata from the new issuer; confirm expected issuer, endpoint URLs and S256 support.
- [ ] Export the signed-in official OpenAPI specs (links below) and validate each endpoint, response schema and security scope before finalizing resource clients.
- [ ] Test local HTTPS trust, loopback binding, state mismatch rejection, denied consent and callback timeout with mocked responses.
- [ ] Complete real Volvo browser consent and code exchange; verify granted scopes and token expiry without logging secrets.
- [ ] Retrieve authorized VINs and verify one Energy, Location and Connected Vehicle read using the generated access token.
- [ ] Confirm actual refresh and a successful API read using the refreshed token; check persistence across CLI restarts and rotation handling.
- [ ] Check missing permission behavior, revoked/expired consent, concurrent refresh handling and redacted logs.

Official specs to export:

- https://developer.volvocars.com/apis/energy/v2/specification/ → `docs/volvo/energy-v2.json` (or actual YAML extension)
- https://developer.volvocars.com/apis/location/v1/specification/ → `docs/volvo/location-v1.json`
- https://developer.volvocars.com/apis/connected-vehicle/v2/specification/ → `docs/volvo/connected-vehicle-v2.json`

If no export control is offered, obtain the specification through Volvo's authenticated documentation rather than bypassing access controls. Non-secret exports and registration settings can be supplied to the coding agent; credentials stay local.

Confirm VIN and fuelType; test capabilities; compare SoC and parked GPS with the Volvo app; check lock/window and tyre states; test partial/null data; confirm refresh and re-login; verify request counts and stale-data display. No live car credentials were used for this report.

08 / REFERENCES

# Sources and research confidence

Official sources \[1–6, 13\] establish the API programme, onboarding, supported regions and versions. Implementation sources \[7–12, 14\] supplement field-level and migration details where the portal required authentication. URLs checked on 11 December 2026; no authenticated OpenAPI download or live VIN test was possible.

**\[1\] Volvo: Getting started; vehicle list and details**

https://developer.volvocars.com/apis/docs/getting-started/  
https://developer.volvocars.com/apis/connected-vehicle/v2/endpoints/vehicle/

**\[2\] Volvo: Test access tokens**

https://developer.volvocars.com/apis/docs/test-access-tokens/

**\[3\] Volvo: Energy v2 release notes and version announcement**

https://developer.volvocars.com/apis/energy/v2/release-notes/  
https://developer.volvocars.com/news/energy-api-updates/

**\[4\] Volvo: Location API v1 overview and OpenAPI specification**

https://developer.volvocars.com/apis/location/v1/overview/  
https://developer.volvocars.com/apis/location/v1/specification/

**\[5\] Volvo: Supported regions**

https://developer.volvocars.com/terms-and-conditions/apis-supported-locations/

**\[6\] Volvo: identity service migration (announcement index accessible; article restricted)**

https://developer.volvocars.com/news/volvoid-migration/  
https://developer.volvocars.com/news/

**\[7\] Home Assistant GitHub: migration and measured token behavior (Nov 2026)**

https://github.com/home-assistant/core/issues/190643

**\[8\] Volvo API playground: independent endpoint and schema reference**

https://github.com/klswar0/Volvo-API-playground/wiki/Energy-API  
https://github.com/klswar0/Volvo-API-playground/wiki/My-volvo-API-connected-vehicle-v2  
https://github.com/klswar0/Volvo-API-playground/wiki/Location-API

**\[9\] openHAB: Volvo Cars binding and scope mappings**

https://next.openhab.org/addons/bindings/volvocars/

**\[10\] Polarn Go client: field envelopes and connected scopes**

https://pkg.go.dev/github.com/polarn/volvo/pkg/volvo

**\[11\] Home Assistant: Volvo integration, setup and limitations**

https://www.home-assistant.io/integrations/volvo/

**\[12\] Volvo Cars API library: diagnostics null values**

https://github.com/thomasddn/volvo-cars-api/issues/7

**\[13\] Volvo: official API code samples and terms**

https://github.com/volvo-cars/developer-portal-api-samples  
https://developer.volvocars.com/terms-and-conditions/

**\[14\] APIs.io: independent Connected Vehicle API summary**

https://apis.io/apis/volvo-cars/volvo-cars-connected-vehicle-api/

**[15] IETF RFC 8252 — OAuth 2.0 for Native Apps**

https://www.rfc-editor.org/rfc/rfc8252

**[16] IETF RFC 6749 — OAuth 2.0, client authentication and authorization code / refresh grants**

https://www.rfc-editor.org/rfc/rfc6749

Revision 2 evidence: the user's Publish application request screenshot confirms DCR and automatic credentials for selected public scopes. Home Assistant [11] and openHAB [9] were rechecked on 11 December 2026 for published credentials and redirect behavior. Community migration discussion [7] was rechecked for PKCE, Basic authentication and reported token lifetimes. The exact CLI URI and local TLS implementation are proposed design choices. No live authorization, token refresh or authenticated specification export was performed in this revision.

Before production: download the official current OpenAPI specifications for Energy v2, Location v1 and Connected Vehicle v2 from the signed-in portal. Verify the capability names, subscription endpoint scope, exact enums and OAuth metadata against your own application.
