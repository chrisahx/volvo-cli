# Volvo CLI and reusable Core SDK — implementation plan

## Goal and scope

Build a small .NET library for Volvo vehicle data and a standalone, agent-friendly CLI using that library. Keep the existing .NET 10 target and two production projects.

- **`Volvo.Core`:** independently packable NuGet library; all Volvo OAuth and resource API HTTP interactions live here.
- **`Volvo.Cli`:** Spectre.Console / Spectre.Console.Cli commands, local authentication orchestration, encrypted secrets, EF Core SQLite storage, and output.
- **First release: read-only.** Agents can consume JSON and trigger their own workflows from vehicle data. Remote vehicle actions, Monta charger control, scheduled collection, and historical telemetry storage are not part of this release.
- The request's reference to “Monta API” is interpreted as **Volvo API**; Monta is the architectural and distribution reference, not a dependency.

This document began as the design plan. Implementation is now delivered as recorded
below; credentials, public releases and live vehicle calls were not part of the change.

## Delivery status

| Slice | Implementation | Remaining acceptance |
|---|---|---|
| Contract / skeleton | Owner-supplied Connected Vehicle v2, Energy v2 and Location v1 exports inspected; two-project boundary retained | Application/redistribution terms and live provider behavior |
| Authentication / persistence | PKCE browser/manual/tunnel login, encrypted SQLite, native/external/file keys, locked rejection-aware refresh | Real consent/callback/rotation and headless/native-vault validation |
| Useful telemetry | Vehicles, account-bound persistent selection, capabilities, battery/charging, location, odometer; typed SDK and exact-source JSON | Owner-run read per API family and actual VIN capabilities |
| Reports | Scope-limited doors/locks, windows, tyres, workshop/engine diagnostics, engine status, fuel, brakes, warnings, statistics; partial status | Real permission and vehicle-specific response validation |
| Command discovery | GET-only command list and accessibility, within supplied scopes | No remote-action commands, regardless of available discovery scopes |
| Distribution | Independent Core consumer, six-RID reusable build, archives/notices/checksums, safe Unix installer, protected independent release workflows, SDK/Blazor docs | Six native CI runs; platform notice review; only Linux x64 executed locally |
| Release readiness | Offline verification and local packaging recorded in implementation-status | Live owner acceptance, versions/publication approval and protected environment setup; no tags/releases published |

See [implementation status](docs/implementation-status.md),
[verified contract and remaining gates](docs/volvo/contract-status.md),
[commands/scopes](docs/commands.md), [server SDK](docs/sdk.md) and
[distribution](docs/releases.md). Implementation completion does **not** close the
owner-only live, legal or release-approval gates below.

## Reference findings

Reviewed `Volvo_XC40_API_Research_v2.md`, the existing project files, and `../monta-cli`, particularly:

- `src/Monta.Core/`: small HttpClient-based clients, token-provider boundary, typed models and API errors.
- `src/Monta.Cli/`: Spectre composition root, output handling, EF Core migrations, local auth and cross-process state lock.
- `Auth/TokenKeys.cs`, `FileTokenKey.cs`, `TokenCipher.cs`, `Storage/PrivateFiles.cs`, and `UnixKeySecurity.cs`: native/external/file encryption-key providers and private-file safeguards.
- `README.md` and `docs/headless-auth-plan.md`: current headless behavior. Older planning documents do not always reflect the implemented automatic file-key fallback.
- `.github/workflows/`, `docs/releases.md`, `scripts/`, and `install.sh`: independent SDK/CLI releases, six-platform standalone distribution and installer checks.

Reuse these patterns and adapt their focused tests. Do not copy Monta's domain commands, charge recovery state, or client-credentials grant into Volvo.

## 1. Confirm the Volvo contract before committing to it

The research explicitly says its schemas and selected callback have not been independently live-verified. Treat it as a design reference, not an authoritative OpenAPI specification.

- Obtain current official Energy v2, Location v1 and Connected Vehicle v2 specifications through the signed-in portal. Save redistributable, non-secret exports under `docs/volvo/`; otherwise document contract details without committing restricted material.
- Confirm app publication, approved read scopes, new client registration, token endpoint authentication method, and acceptance of **`https://localhost:8443/callback`**.
- Check OIDC discovery against the expected issuer `https://auth.volvocars.com/realms/volvocars`, trusted HTTPS endpoint host and PKCE S256 support. Do not implement the legacy identity service.
- Resolve exact capability names, field envelopes, pagination, timestamps, error schemas and units against the specifications and sanitized examples.
- Confirm application terms permit the intended use. The research's suggested private/personal registration wording is not approval for operating a shared public integration.
- Distribution initially uses **bring-your-own Volvo app registration**: users supply their own client ID, secret and VCC API key. Never ship a shared confidential client secret or API key in source, packages or executables. Revisit registration/client type separately if a shared public application is desired.

**Gate:** skeleton and offline auth/storage work can proceed, but API model completion and claims of working login require this contract check and an owner-run live validation. No credentials should be sent through chat.

## 2. Keep the architecture small

Proposed layout; add files only as functionality needs them:

```text
src/
  Volvo.Core/
    VolvoClient.cs
    VolvoAuthClient.cs
    IVolvoTokenProvider.cs
    VolvoApiException.cs
    VolvoTransport.cs
    Models/                    # Authentication, vehicles, energy, location, status
  Volvo.Cli/
    Program.cs
    CliApplication.cs          # One composition root and Spectre registration
    Commands/                  # Auth, vehicle selection and read commands
    Auth/                      # Login UI/callback, LocalAuth, cipher and key handling
    Storage/                   # DbContext, local store, private files, migrations
    Output/                    # Human and JSON rendering/error mapping
    Properties/PublishProfiles/Standalone.pubxml
tests/
  Volvo.Tests/
    Core/
    Cli/
    Fixtures/
scripts/                       # Packaging and isolated smoke checks
.github/workflows/
```

### Core boundary

- Use injected `HttpClient`, async methods with cancellation, `System.Text.Json`, typed DTOs and one small transport helper. Keep production dependencies minimal; no Spectre, EF Core, SQLite, Latchkey, file storage, browser launcher or web host in Core.
- `VolvoClient` exposes explicit reads for vehicles, details, energy capabilities/state, location and supported Connected Vehicle resources. Do not introduce a generic endpoint/plugin framework or generate a large SDK for unused endpoints.
- `VolvoAuthClient` owns discovery, authorization request/PKCE protocol helpers, code exchange and refresh. The host owns the transaction lifetime, user interaction and storage.
- `IVolvoTokenProvider` supplies a current token and supports renewal after rejection. Define rejection-aware renewal so a failed request cannot cause duplicate refreshes after another process already replaced its token.
- Set bearer and VCC key headers on individual resource requests, not shared default headers. Never send the VCC key to OAuth endpoints or client secrets to resource endpoints. Use trusted destinations and disable automatic redirects on CLI-created authenticated HTTP clients; document equivalent requirements for SDK consumers.
- Expose sanitized API failures with status, safe provider error code, request ID and Retry-After when available; never include arbitrary response bodies or credentials in exception messages.
- Do not interpret an ID token as an API access token. No ID-token-based user authentication is needed for telemetry; adding it later requires full OIDC validation.

### Reuse outside the CLI

- Consumers construct the client with HttpClient, their app configuration and their own token-provider implementation. They do not reference the CLI or inherit its storage decisions.
- Document a Blazor **server-side** example. Blazor WebAssembly must use a server-side backend for confidential credentials and refresh-token storage; a reusable library does not make shipping secrets to a browser safe.
- Keep SDK and CLI JSON presentation separate. CLI output can evolve without forcing UI consumers to use terminal-oriented result types.

## 3. Implement secure auth and headless persistence first

### Same storage behavior as Monta

Use EF Core SQLite with migrations, not a repository/unit-of-work layer. Start with one saved account, one selected VIN, a credential record and retryable key-cleanup state.

- Encrypt the saved **client secret, VCC API key and token set**, including sensitive token metadata, with AES-256-GCM and a fresh random nonce per encryption. Unlike Monta, Volvo needs client authentication again during refresh, so its client secret cannot simply be discarded after login.
- Use versioned, Volvo-specific encryption purpose data. Store the key-provider discriminator and refresh-pending state beside the encrypted payload. Do not claim that SQLite itself is encrypted.
- For a new store: explicit `VOLVO_ENCRYPTION_KEY` first (base64, exactly 32 random bytes); otherwise native vault through Latchkey; otherwise a cryptographically random private file key. Invalid explicit keys fail rather than falling back.
- Reuse an existing valid orphan file key from an interrupted first login before trying to create another. Corrupt orphan keys require explicit cleanup.
- Existing credentials always use their recorded provider. Missing/corrupt keys or a locked vault must fail with recovery guidance, never trigger fallback or silent replacement. Provider changes initially require logout/login.
- Use Volvo-specific vault identifiers and paths. Default Linux database: `~/.local/share/volvo-cli/volvo.db`; file key: `~/.config/volvo-cli/keys/<store-id>.key`. Respect appropriate absolute XDG paths and support `VOLVO_DATA_DIR` for isolation.
- Derive the file-key store ID from the canonical database path as Monta does. Use private platform-equivalent directories on macOS/Windows.
- Preserve Monta's exclusive key creation, flush-before-use, Unix `0700` directories / `0600` files, ownership validation, current-user Windows ACLs, regular-file checks, and symlink/reparse-point defenses. Do not weaken these safeguards to reduce line count.
- Use a cross-process file lock for migrations and credential/key state changes. Validate database and lock paths; private directories must also protect SQLite journal/sidecar files.
- Warn once when first selecting file-backed encryption, including a structured `file_key_storage` JSON warning. Anyone obtaining both file key and database can decrypt the secrets; a separate directory is not a strong security boundary. Same-user compromise remains a risk with any provider.
- Logout removes local secrets and selected-account state, then deletes only the associated CLI-managed key with retryable cleanup. Never delete an external key or claim secure erasure/remote revocation.

### Volvo browser authorization, not Monta's grant

- `volvo auth login` accepts credentials via hidden prompts or injected environment values (`VOLVO_CLIENT_ID`, `VOLVO_CLIENT_SECRET`, `VOLVO_API_KEY`). Do not accept secrets as ordinary command-line arguments.
- Use authorization code flow with PKCE S256 and random state. Keep state, verifier and code in memory. Every CLI login mode requests the full fixed owner-approved scope list, including location and GET-only command discovery; `VOLVO_SCOPES` is obsolete and ignored. Never add `offline_access` or unlisted scopes. SDK hosts retain control of their requested scopes. Existing sessions need a new `volvo auth login` for expanded consent; refresh and environment changes cannot expand a grant. Persist actual grants only, treating omitted metadata as unknown; consent does not guarantee vehicle feature support.
- Default local mode starts a short-lived HTTPS callback listener before launching the system browser. Bind loopback only, validate exact destination/path/host/state, reject duplicate parameters, handle denial/timeout/cancellation, and consume a transaction once.
- Use the exact registered redirect URI throughout. Require a trusted localhost certificate with protected private key, fail clearly on certificate/port problems, and never silently switch to HTTP or disable Volvo TLS verification. Host the listener only in CLI, using a supported .NET HTTPS server rather than hand-written HTTP/TLS parsing.
- Disable callback access logging; return only a minimal no-store/no-referrer local page without external resources.
- Provide explicit `auth login --manual` for headless Debian: print the authorization URL, open it on a trusted browser machine, and enter the returned callback URL into a local no-echo terminal prompt. Validate its exact destination and state before code exchange. The browser may show an unreachable localhost page; this fallback still needs real Volvo validation.
- Document an SSH loopback-tunnel alternative with a trusted localhost certificate on the browser machine. Do not expose the callback publicly. If manual completion is rejected by Volvo, a verified tunneled callback is the supported path rather than inventing a device-code/password flow.
- JSON/noninteractive mode never prompts or launches a browser. Missing authorization returns actionable structured guidance. Initial consent remains interactive; subsequent unattended reads use refresh without a browser. There is no promise of permanent, fully unattended authorization.

### Refresh safeguards

- Refresh before actual returned expiry with a small margin. Respect provider-returned scope and optional refresh expiry; do not hardcode community-observed session lifetimes.
- Obtain the state lock, reread saved credentials and refresh only if still necessary. Persist refresh-pending intent before sending, then atomically save rotated tokens before releasing the lock. Retain the old refresh token when a successful response omits a replacement.
- On a resource 401, request rejection-aware refresh and retry the GET once. A second 401 fails with login guidance. External fixed-token providers may report that renewal is unavailable.
- Never blindly replay code exchange or refresh after ambiguous network failure, cancellation or a crash. `invalid_grant` requires login, not a retry loop. Treat only contract-verified non-consuming failures as safe to retry.
- Keep browser interaction outside the state lock; reacquire and recheck saved-state identity before committing login so overlapping login/logout cannot silently overwrite a different account.

## 4. Build useful reads and a predictable CLI contract

Executable name: **`volvo`**, matching Monta's short executable naming. Repository remains `volvo-cli`; documentation will translate the research's illustrative `volvo-cli` commands.

Initial commands:

```text
volvo --version
volvo auth login [--manual]
volvo auth status [--json]
volvo auth logout [--json]
volvo vehicles [--json]
volvo vehicle [--vin VIN] [--json]
volvo vehicle select VIN
volvo capabilities [--vin VIN] [--json]
volvo battery [--vin VIN] [--json]
volvo charging [--vin VIN] [--json]
volvo location [--vin VIN] [--json]
volvo odometer [--vin VIN] [--json]
volvo status [--vin VIN] [--json]
```

- VIN precedence: explicit `--vin`, saved selection, sole authorized vehicle. With multiple vehicles and no selection, prompt only on an interactive terminal; otherwise return an explicit selection error. Never silently choose the first car.
- Start `status` with energy, doors/locks and odometer. Offer explicit sections for windows, tyres, diagnostics, warnings and statistics as their verified Core methods are added. Location is opt-in to aggregated reports because it is especially sensitive.
- `battery` and `charging` share one Core energy-state method. Avoid duplicated endpoint logic or unnecessary capability/discovery reads on every invocation. Capabilities are explicitly discoverable; do not add a persistent capability cache until demonstrated necessary.
- Preserve null/missing/unsupported/error field states, source units and source timestamps. Unknown enum strings must not break parsing or become false/zero. Keep the three API response shapes distinct instead of forcing them into one incorrect wire envelope.
- Display energy power in kW while preserving the original watt value/unit in structured data. Label position “last known location”; respect longitude/latitude order. Tyre states are warnings, not numerical pressure. Missing timestamps mean unknown age, not fresh data.
- Include fetch time and per-field source timestamps/status so agents can assess freshness. An aggregate is not an atomic snapshot. Partial reports identify failed sections and return a nonzero exit code when a requested section fails; valid unsupported properties are not transport failures.
- Human output uses Spectre tables and escaped/untrusted text. `--json` produces exactly one JSON object with `data` or `error`, plus documented metadata/warnings as needed; no ANSI, progress output or secret prompts.
- Match Monta's simple exit categories: `0` success, `2` arguments/selection errors, `3` authentication/permission errors, `1` operational/API/partial failure. Use stable machine-readable error codes for finer distinctions.
- Auth status reports provider, expiry and granted scopes, never credentials. Avoid VIN/location in diagnostic logs; explicitly requested vehicle/location command output is private data for the caller to handle.
- Apply bounded, cancellation-aware retries only to safe GETs: respect Retry-After on 429 and capped backoff/jitter on transient network/5xx failures. Keep one retry budget and finite total deadline. No background polling or automatic vehicle actions.

## 5. Keep tests focused and offline by default

Use one `Volvo.Tests` project with xUnit, a fake HttpMessageHandler, injected TimeProvider/native vault, and temporary **real migrated SQLite** databases. No large mocking framework or architecture test suite.

High-value coverage:

1. **Core contract:** paths, per-request headers, OAuth form encoding (including Basic client-credential encoding), discovery validation, API envelopes, unknown fields/enums, nulls, units, timestamps and sanitized errors.
2. **OAuth:** PKCE/state, wrong or duplicate callback parameters, unexpected host/path, denied consent, timeout, cancellation, manual callback validation, TLS/port configuration failures; no code replay.
3. **Storage/security:** native preference, automatic file fallback, invalid external keys, persisted-provider behavior, tamper detection, unsafe permissions/paths, missing keys, orphan reuse, logout cleanup and secret-free output.
4. **Lifecycle/concurrency:** expiry margin, omitted rotated token, restart persistence, two readers sharing one refresh, rejected-token refresh, refresh-pending crash recovery and ambiguous outcomes. Include a small process-level lock test, not just in-memory tasks.
5. **Commands:** VIN precedence, no prompt under JSON/redirected input, one-object JSON success/error output, partial/stale/unsupported data, exit codes and absence of embedded credentials.
6. **Distribution:** independent package consumer, extracted executable, SQLite initialization without .NET installed, archive/installer validation and update failure safety.

Opt-in live tests are read-only and excluded from normal CI. The owner validates real browser consent, refresh/rotation, one read per API family, actual VIN capabilities and headless Debian persistence without Secret Service. Do not record identifiable live fixtures or secrets.

For C# implementation/refactoring, follow `.agents/skills/codehealth/SKILL.md`: CSharpier, focused CodeHealth review, actionable fixes and tests; avoid metric-driven rewrites of declarative wiring.

## 6. Match Monta's packaging and GitHub workflow split

- Pin the .NET SDK in `global.json`; add local formatting/tool configuration. Keep compatible package versions explicit, with EF tooling private to development.
- Core packs only `Volvo.Core` with README, license and repository metadata. Verify by restoring it into an isolated consumer without a project reference or CLI dependencies.
- CLI is non-packable, self-contained and single-file with native-library extraction for SQLite. Start without trimming or Native AOT. Users need ordinary OS dependencies, not an installed .NET SDK/runtime; Linux targets glibc initially, not Alpine/musl.
- Target `linux-x64`, `linux-arm64`, `osx-x64`, `osx-arm64`, `win-x64`, `win-arm64`, each built and smoke-tested on a matching runner.
- Archives: `volvo-v<version>-<rid>.tar.gz` on Unix, `.zip` on Windows; executable, LICENSE and reviewed third-party notices only. Generate `SHA256SUMS` and embed the version for `volvo --version`.
- Adapt Monta's small packaging/installer scripts and their tests rather than introducing a release framework. Installer supports latest stable, explicit version and custom directory, verifies checksum/archive members, stages privately, smoke-tests and switches atomically. No sudo, profile editing or auth-state changes.
- Document per-user native extraction location/security, Debian prerequisites, unsigned/not-notarized initial binaries, PATH and Windows ZIP installation. Checksums provide integrity, not publisher authentication.

Workflows:

| File | Trigger | Responsibility |
|---|---|---|
| `ci.yml` | Branch push / PR | Offline cross-platform tests, formatting, script tests, Core package consumer and reusable standalone builds |
| `build-standalone.yml` | Reusable workflow | Six RID publishes, archives, native smoke tests, Unix installer tests and Linux no-.NET container check |
| `release-cli.yml` | `vX.Y.Z` / prerelease tags | Validate/test, build all platforms, checksums and protected GitHub Release |
| `release-core.yml` | `core-vX.Y.Z` / prerelease tags | Pack/test isolated Core consumer and publish separate SDK release |

CLI and SDK versions are independent. Core releases and all prereleases use `latest=false`; only stable CLI releases become the installer's latest. Keep publishing permissions confined to publishing jobs and use a protected `github-release` environment.

As in Monta, attach `.nupkg` to the SDK GitHub Release first. **NuGet.org publication is a separate gated setup** requiring package-ID availability, ownership, explicit approval and trusted publishing; do not silently add an API-key publishing step.

Review the existing LICENSE and dependency redistribution requirements before release. Never create/push tags or publish packages without approval.

## Delivery sequence and completion gates

1. **Contract and skeleton:** record verified registration/spec assumptions, SDK/CLI boundaries, package/tool configuration and minimal offline harness.
2. **Auth vertical slice:** Core OAuth, encrypted EF storage, Monta-equivalent key handling, local/manual authorization and refresh. Prove save/restart/read/logout on headless Debian; explicitly record any still-unverified Volvo callback behavior.
3. **Useful telemetry:** vehicles/selection, capabilities, battery/charging, location and odometer, with stable human/JSON errors and timestamps. Validate against owner-run reads before declaring compatibility.
4. **Reports:** doors/windows/tyres/diagnostics/warnings/statistics and partial status aggregation, limited to verified contracts and actual scopes.
5. **Distribution:** isolated Core consumer, six standalone builds, installer, CI/release workflows, README security and agent examples.
6. **Release readiness:** offline suite and packaging pass, live auth/refresh validated, limitations documented, owner approves versions and publication.

Keep each slice independently testable. Do not add extra production projects, CQRS/MediatR, generic repositories, a plugin system, a daemon, an AI SDK, or a historical data warehouse. The CLI provides reliable observations; the caller decides how to act on them.
