# Volvo CLI and Core SDK

.NET 10 read-only Volvo CLI and reusable Core SDK. Authentication, encrypted
refresh persistence, scope-limited vehicle reads, reports and distribution tooling
are implemented. **Live Volvo compatibility and release approval remain pending.**
See [PLAN.md](PLAN.md), [contract status](docs/volvo/contract-status.md),
[commands/scopes](docs/commands.md), [server SDK](docs/sdk.md), and
[authentication setup](docs/authentication.md) for desktop and headless Debian.

## Build and test

```sh
dotnet tool restore
dotnet test VolvoCLI.slnx
dotnet run --project src/Volvo.Cli -- --version
dotnet run --project src/Volvo.Cli -- auth status --json
dotnet run --project src/Volvo.Cli -- auth logout --json
python3 scripts/verify-core-package.py
```

No credentials or live Volvo calls are needed for tests. Tests use synthetic OAuth
responses, injected vaults/clocks, real migrated temporary SQLite databases and a
child-process state-lock test. No public release has been produced.

The CLI uses Spectre. `--json` emits exactly one object with `data` or `error`,
without ANSI, prompts or progress output. Help/version text is wrapped under
`data.text` in JSON mode. Exit codes: 0 success, 2 arguments, 3 login/permission,
1 operational failure. Human error messages go to stderr; JSON errors go to stdout.
Missing authorization never launches a browser in JSON mode.

## Discover commands

`volvo` (no arguments) and `volvo --help` show the command tree. Every command
and branch has examples and applicable options: try `volvo auth login --help`,
`volvo vehicle --help`, `volvo location --help` or `volvo status --help`.
Start with `volvo auth login`, then `volvo vehicles`. `vehicle` reads details;
`vehicle select VIN` saves an authorized local selection without changing the car.
`commands` reads Volvo's command-discovery endpoint; it is not CLI help.

## Vehicle reads

Explicit `--vin` overrides saved selection; otherwise reads use the saved selection,
then the sole authorized vehicle. Interactive multiple-vehicle choice is temporary;
JSON/redirected reads need an unambiguous VIN/selection. Only `status` accepts
`--sections`; its default is `energy,doors,odometer` and location remains opt-in.

```sh
volvo vehicles --json
volvo vehicle select YOUR_17_CHARACTER_VIN
volvo capabilities --json
volvo battery --json
volvo charging --json
volvo odometer --json
volvo status --sections energy,doors,odometer --json
volvo location --json  # explicitly requested private last-known location
```

Every CLI login requests all owner-approved scopes, including location and read-only
command discovery. `VOLVO_SCOPES` is obsolete and ignored. Existing sessions need
one new `volvo auth login`; environment changes or refresh cannot add consent.
Volvo determines the actual grant; broader consent does not guarantee vehicle
feature support. Location remains opt-in for aggregated reports. See the exact
[scope/command table and JSON contract](docs/commands.md). Read-only command
listing/accessibility is supported; remote actions and VOC subscription are not.
Reports preserve source timestamps, units, missing/null/unsupported fields and
identify failed sections with nonzero exit. Fetch time is not measurement freshness.

## Agent skill

Give an agent the installed `volvo` executable and the complete
[`skills/volvo-cli/`](skills/volvo-cli/SKILL.md) directory, including its
`references/` subdirectory. Copy `volvo-cli/` into the agent's supported skills
location (for example, `.agents/skills/volvo-cli/` for agents using that convention).
The skill is portable; it does not depend on this repository being present.

Configure authentication separately as the owner before handing off the tool.
The skill covers read-only vehicle workflows, JSON/partial-result handling,
last-known data and explicitly requested location. It does not authorize credential
changes or vehicle actions. Validate availability with `volvo --version` and
`volvo --help`; installation and the skill do not establish live API compatibility.

## Authenticate and test

On a desktop with a .NET 10 SDK, trust a localhost certificate first:

```sh
dotnet dev-certs https --trust
dotnet run --project src/Volvo.Cli -- auth login
dotnet run --project src/Volvo.Cli -- auth status --json
dotnet run --project src/Volvo.Cli -- auth refresh --json
```

Login asks for credentials without echo. On headless Debian use
`auth login --manual`; it needs no local certificate. A real SSH-tunneled HTTPS
callback uses `auth login --no-browser`. See [the guide](docs/authentication.md)
for certificate protection/trust, scopes, environment inputs and recovery.
Do not share credentials or authorization/callback URLs. JSON login never prompts.

## Current Core boundary

`Volvo.Core` is independently packable with no third-party runtime dependencies.
It exposes `VolvoAuthClient`, single-use PKCE transactions, token DTOs,
rejection-aware `IVolvoTokenProvider`, and the read-only `VolvoClient` with explicit
vehicle, energy, location and Connected Vehicle methods. It does not depend on
Spectre, SQLite, EF, native vaults or the CLI. Typed DTOs and the exact source JSON
are returned with local fetch time. See [SDK/Blazor Server integration](docs/sdk.md).

SDK consumers must inject an HttpClient with **automatic redirects disabled**, a
finite timeout and normal TLS verification. The host must also bound the complete
operation/body-read deadline using cancellation (HttpClient timeout alone does not
bound streaming response reads). Core caps OAuth bodies at 64 KiB, never replays
code exchange or refresh, and only allows the pinned trusted OAuth destination.
No VCC API key is accepted or sent by the OAuth client. ID tokens are never used as
API access tokens.

`VolvoClientCredentials` requires the app's explicit Basic or Post authentication
method. Basic credentials are individually form-encoded before Base64 encoding.
Request only owner-approved scopes; no default scope/session lifetime is assumed.
The host owns certificate handling, user interaction, callback timeout/cancellation
and persistence. Never log authorization URLs, callbacks, codes or token objects.

Use this SDK only server-side for confidential registration, including Blazor
Server. Blazor WebAssembly needs a backend for secrets and refresh tokens.

## Local security

The CLI auth store supports one encrypted account and a selected-VIN row.
Client ID, client secret, VCC key, token set, scopes and token expiry metadata are
AES-256-GCM encrypted together, with fresh nonces and Volvo-specific purpose data.
**SQLite itself is not encrypted.** Selected VIN and key-provider/refresh-pending
state are not encrypted; protect the database as private data.

New credentials select:
1. `VOLVO_ENCRYPTION_KEY`: Base64, exactly 32 random bytes; invalid values fail.
2. Native user vault through Latchkey.
3. Private random file key if native storage is unavailable.

Saved credentials always use their recorded provider. Missing or corrupt keys and
locked vaults fail, never silently replace keys or switch provider. Valid orphan
file keys from interrupted first saves are reused; corrupt orphan keys need
explicit cleanup. Provider changes require logout/login. File-backed storage
returns a `file_key_storage` warning on first save: possession of both key and
database permits decryption. Separate directories are not a strong security
boundary; same-user compromise remains a risk for every provider.

Linux defaults:
- Database: `~/.local/share/volvo-cli/volvo.db` (absolute `XDG_DATA_HOME` respected).
- Key: `~/.config/volvo-cli/keys/<store-id>.key` (absolute `XDG_CONFIG_HOME` respected).
- `VOLVO_DATA_DIR` overrides the database directory and must be absolute.
- Key IDs derive from the canonical database path; native keys are also per-store.
  macOS/Windows use user application directories. For complete Linux test isolation,
  set both `VOLVO_DATA_DIR` and `XDG_CONFIG_HOME`.

Directories/files require private ownership and permissions (0700/0600 on Unix;
current-user protected ACLs on Windows). Links/reparse points, unsafe regular-file
types and Unix hard links are rejected. The state lock protects migrations and
credential/key transitions. Refresh intent is saved before sending; ambiguous
outcomes require login rather than replay. Concurrent readers reread under lock,
and a rejected older access token does not refresh an already-replaced token.
Browser tickets are invalidated by a concurrent login/logout.

Logout removes saved secrets and selection before deleting only its managed key.
Failed key deletion is retryable with `auth logout`. External keys are never deleted.
This is **not** remote revocation or secure erasure; SQLite journals/backups may
retain previously encrypted bytes.

## Standalone foundation

```sh
dotnet publish src/Volvo.Cli -c Release -r linux-x64 -p:PublishProfile=Standalone -o artifacts/linux-x64
python3 scripts/smoke-standalone.py artifacts/linux-x64/volvo
```

Publish is self-contained, single-file, untrimmed and includes native SQLite
extraction. Native libraries extract to the .NET per-user bundle extraction
location; set `DOTNET_BUNDLE_EXTRACT_BASE_DIR` to an absolute private, non-shared
directory when needed. Ordinary OS dependencies (glibc, ICU, OpenSSL and libstdc++)
are still required. Alpine/musl is not supported. Six-platform packaging,
installation and independent protected release workflows are configured. See
[build/install/release instructions](docs/releases.md). Six matching-platform CI
runs and live owner acceptance remain required; binaries are not signed/notarized.
No tags or public releases have been created.
