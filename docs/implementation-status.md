# Offline foundation delivery

This implements the contract/skeleton slice and the offline parts of the auth
vertical slice in PLAN.md. It does **not** complete the full plan. The
[contract gate](volvo/contract-status.md) lists owner inputs and remaining work.
No authoritative API exports were available; no live calls or publication occurred.

## Implemented

- Two .NET 10 production projects, independent Core package and non-packable
  Spectre CLI, pinned SDK/CSharpier/EF tool and explicit package versions.
- Pinned OIDC discovery validation, trusted OAuth endpoints, PKCE S256/random state,
  single-use callback validation and code exchange, explicit Basic/Post client
  authentication, refresh parsing, bounded response bodies and sanitized errors.
- One-account EF SQLite migrations; whole-payload AES-GCM encryption of app
  credentials and sensitive token metadata; external/native/file key providers.
  Monta's private-file and native-vault patterns were adapted under the repository's
  existing MIT license, with Volvo/per-store identifiers and stricter pre-existing
  state-path validation. No Monta grants, domain commands or recovery pointers copied.
- Orphan file-key reuse, persisted-provider enforcement, retryable managed-key
  cleanup, cross-process locking, login-state revision checks, refresh-pending
  crash protection, rejection-aware renewal, omitted-token/scope preservation.
- `--version`, `auth status`, `auth logout`, one-object JSON and sanitized errors.
  `auth login [--manual]` returns a specific contract-gate error without reading
  credentials, prompting, launching a browser, making HTTP calls or persisting login.
- Offline xUnit suite, isolated package-consumer check, standalone publish profile,
  executable/SQLite smoke script and initial CI. Release/installer automation and
  the remaining five standalone platform targets are not implemented.

## Verification run locally

- Baseline skeleton build passed before implementation.
- `dotnet test VolvoCLI.slnx -c Release`: **64 passed**.
- CSharpier format/check on changed C# sources and tests: passed.
- `dotnet ef migrations has-pending-model-changes --project src/Volvo.Cli`: none.
- `python3 scripts/verify-core-package.py`: packed Core and restored/ran an isolated
  consumer with an empty NuGet cache and only the local feed; no CLI dependencies.
- Linux x64 self-contained single-file publish and `smoke-standalone.py`: passed.
- The same smoke check in Debian bookworm-slim, with OS prerequisites but no
  installed `dotnet`: passed, including migrated native SQLite initialization.
- `git diff --check` and Python syntax compilation: passed.

Cross-platform CI is configured but macOS/Windows jobs have not been run here.
Native vault behavior is tested via an injected store, not real OS vault services.
Tests validate a fake protocol contract, not provider compatibility. Certificate,
listener, browser, real rotated tokens and live Debian headless login remain untested
and unimplemented at the CLI boundary.

## CodeHealth review

Reviewed the changed behavioral production C# together, after formatting. Tests,
EF migrations/snapshot, the declarative DbContext and top-level Program wiring were
excluded from metric review (not from builds/tests/formatting). CliApplication was
included because it also contains behavioral output/exception handling.

Refactoring separated bounded/sanitized OAuth response handling, token parsing and
client-credential authentication, and extracted credential validation and first-save
warning construction. Client identity is now bound to its authorization transaction.
Empty collection expressions that the installed analyzer could not parse were replaced
with explicit `Array.Empty<T>()`; final analysis supports all measured metrics with
no syntax errors and no duplicate groups in the reviewed scope.

Remaining warnings were reviewed and retained rather than performing metric-driven
rewrites:

- PKCE/callback/trusted-URI and token-response validation has several independent
  explicit security checks. Keeping destination and state invariants visible is
  preferable to obscuring them in unrelated helper predicates.
- OAuth functions and locked refresh operations have more than three parameters;
  these are explicit protocol inputs, cancellation, and transaction-scoped state.
  Related confidential client fields already have a dedicated credentials type.
- Login commit (39 body lines) and refresh (31) retain cohesive lock/crypto/save
  sequencing and key-zeroing rather than splitting the transaction for a line target.
- CLI composition/output error mapping and platform directory selection retain
  cohesive wiring, stable error categories and explicit platform branches.

This is not a warning-free CodeHealth result and does not establish correctness or
security. No suppression configuration or weakened private-file checks were added.
The installed CodeHealth version did not accept the skill's `--` path separator;
analysis succeeded using file paths before `--language csharp --format json` instead.
