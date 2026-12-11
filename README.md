# Volvo CLI and Core SDK

.NET 10 read-only Volvo client **under construction**. See [PLAN.md](PLAN.md) and
[contract status](docs/volvo/contract-status.md). This is an offline foundation,
not a working vehicle integration. Login deliberately returns
`contract_verification_required`; telemetry commands are not implemented yet.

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

## Current Core boundary

`Volvo.Core` is independently packable with no third-party runtime dependencies.
It currently exposes `VolvoAuthClient`, a single-use PKCE transaction, sanitized
OAuth failures, token DTOs and a rejection-aware `IVolvoTokenProvider` interface.
It does not depend on Spectre, SQLite, EF, native vaults or the CLI. The resource
`VolvoClient` awaits verified contracts.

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

The offline CLI auth store supports one encrypted account and a selected-VIN row.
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
installation and release automation remain pending; do not treat these development
builds as signed/notarized or production-ready distributions.
