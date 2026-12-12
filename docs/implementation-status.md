# Implementation status

The remaining read-only SDK, telemetry/report commands and distribution tooling
from PLAN.md are implemented on top of the existing authentication foundation.
Owner-only live, legal, cross-platform and release-approval gates are still open.
See [commands/scopes](commands.md), [SDK/Blazor Server](sdk.md),
[distribution](releases.md) and [contract status](volvo/contract-status.md).
No live Volvo calls, credentials, tags or public publication were used.

## Clear, complete command help

Implemented [command-help-plan.md](command-help-plan.md) without new vehicle
features, scope policy, SDK policy or output schemas. Existing worktree changes
were preserved.

- Inventoried root/no-argument behavior, both branches, all registered commands
  and nested commands (27 help surfaces); captured baseline help before editing.
  Help now has distinct summaries, contract-reviewed limitations, applicable
  arguments/options, VIN precedence and copyable synthetic examples.
- Inspected pinned Spectre.Console.Cli 0.57.2 APIs. Built-in examples, usage,
  arguments, options and command tables are retained. The framework has no global
  option-registration API and omits default-command settings from branch help;
  a small HelpProvider extension supplements descriptions/global `--json` and
  renders default-command options for `vehicle`. No custom help framework or
  duplicate JSON parser settings were introduced.
- Split individual read settings from status settings and registered a typed
  status command over the same read execution logic. Only status advertises or
  accepts `--sections`; all individual reads retain rejection. Status help lists
  every section, real defaults, replacement/trimming/deduplication behavior,
  partial exit 1, non-atomic reads and opt-in location.
- Authentication help distinguishes interactive browser/manual/tunnel setup,
  certificate prerequisites, local metadata, one-shot refresh and local logout.
  Resource help describes the supplied fields, shared battery/charging Energy
  response, private last-known location and discovery-only command endpoints.
  README and command/authentication references match. SDK examples/policy were
  unaffected and were not changed.
- Added 46 offline regression cases across all 27 help surfaces, with an
  independent inventory compared recursively with Spectre's registered command
  tables. Covers human/JSON help, options/usage/examples, defaults/sections,
  all individual-read section rejection, nested branches, global flag placements,
  delimiter behavior and no-argument help. Injected guards prohibit HTTP,
  prompts/browser/listener activity; isolated directories remain empty and no
  native key is written. No credentials or live Volvo calls were used.

Verification:

- Baseline Release offline .NET suite: **177 passed**; final: **223 passed**.
  Focused help/argument tests passed; Release build has no warnings/errors.
- Python release/installer suite: **15 passed, 1 opt-in archive case skipped**.
  Unix PTY hidden-input/terminal-restoration checks and isolated Core package
  consumer pack/restore/compile/run checks passed.
- Manually inspected root, vehicle/auth branches and location/status/login help
  at 45 and 100 terminal columns. Spectre wraps long tables/examples naturally
  on narrow terminals; short copyable examples remain available.
- Pinned CSharpier format/check and diff whitespace checks passed on task files.
  CodeHealth reviewed the help rendering and shared read logic together: metrics
  supported, no syntax diagnostics or duplicate groups, no findings in the new
  help renderer. Existing scope-map (complexity 18), section-policy (8) and
  partial-result execution (6) warnings remain: cohesive explicit policies/error
  handling were retained rather than metric-refactored. Declarative registration
  and help maps, property-only settings and tests were not metric-refactored.
- No live consent, vehicle compatibility, cross-platform or real-archive checks
  were performed for this help-only change.

## Fixed CLI login scopes

All interactive login modes now request the same ordered 20 owner-approved scopes;
legacy `VOLVO_SCOPES` values are ignored. Documentation and missing-consent recovery
guidance reflect the new policy. SDK authorization remains host-controlled.

Verification for this change:

- Baseline: 159 .NET tests; final Release offline suite: **177 passed**.
- Scope matrix covers absent, empty, whitespace, narrow, duplicate and unlisted/action/
  offline scope environment values across browser, manual and no-browser login.
- Actual returned grants and omitted metadata persistence/reporting are covered;
  refresh forms explicitly exclude scope expansion. Existing permission, opt-in
  location, PKCE/callback and noninteractive safeguards remain covered.
- Python release/installer tests: 15 passed, one opt-in real-archive test skipped.
  Unix PTY hidden-input/restoration and isolated Core package consumer checks passed.
- Changed C# and tests formatted and checked with pinned CSharpier; diff whitespace
  check passed. CodeHealth reviewed the two changed production files with supported
  metrics, no syntax diagnostics and no duplicate groups. Existing credential-helper
  parameter-count and declarative endpoint-dispatch complexity warnings are retained:
  explicit inputs and a cohesive dispatch map do not warrant metric-only refactors.
- No live consent or cross-platform execution performed. Owner must run a new login,
  inspect `volvo auth status` and validate a read; broader consent cannot establish
  vehicle compatibility. Do not share sensitive URLs, credentials or vehicle output.

## Read-only delivery and verification

- Inspected all three owner-supplied specification exports; distinct direct and
  enveloped wire models, open enum values, nullable/unknown fields and exact raw
  source JSON retained with local fetch times. Timestamp strings/units are not
  reinterpreted as fresh/zero data. Energy charging capability/state naming
  mismatch and unspecified Location timestamp are documented explicitly.
- Added explicit Core GET methods with fixed trusted destinations, request-local
  bearer/VCC headers, bounded bodies/deadlines, a single four-request retry budget,
  rejection-aware renewal once, safe errors/trace IDs and Retry-After guidance.
- Vehicles/details, persistent authorized VIN selection and interactive one-read
  choice, capabilities, battery/charging, last-known location, odometer and all
  scoped signal reports. Unknown grant metadata is not fabricated; known missing
  scopes fail before resource HTTP. Saved selections and token providers are
  account-bound so concurrent login/logout cannot switch their account silently.
- GET-only command list/accessibility now use the two supplied discovery scopes.
  No action commands, VOC subscription, polling, telemetry storage or extra
  production projects. Battery/charging share one Energy state method.
- Human tables escape untrusted text and show charging watts as kW. JSON preserves
  original values/units, exact missing/null distinctions, per-field source times,
  per-section errors and rate-limit metadata. Location is opt-in to status;
  requested section failures return partial data and exit 1.
- Added six-RID native build/archive workflow, notices/checksums, safe Unix installer
  and independent protected CLI/Core release workflows. No NuGet.org upload step.
- Baseline on entry: **97 .NET tests passed**. Final
  `dotnet test VolvoCLI.slnx -c Release`: **159 passed**.
- Python release/installer suite: **16 passed with the real Linux archive enabled**;
  ordinary fixture-only invocation skips its one opt-in real-archive test.
- Isolated versioned Core NuGet consumer with an empty package cache and local-only
  feed: pack/restore/compile/run passed, no runtime dependency beyond Core itself.
- Final Linux x64 self-contained single-file publish, archive generation, version
  smoke, expanded signed-out JSON/SQLite/resource-command smoke, real-archive
  install/update/failure safety, and Unix PTY checks passed. The expanded smoke
  caught an abstract-settings command-instantiation bug in `vehicles`; it was fixed
  and covered by both signed-out and authorized command regression tests.
- Debian bookworm-slim with required OS packages and **no dotnet installation**:
  extracted executable JSON/SQLite checks and terminal secrecy/restoration passed.
- CSharpier format/check on task-changed C# and tests; `git diff --check` and Bash
  installer syntax check passed. Six-platform CI and real Volvo/native-vault
  behavior have not been run here; only Linux x64 execution is verified locally.

### Telemetry CodeHealth review

Formatted production changes were analyzed together; tests were formatted but
excluded from metrics. Property-only DTOs have no function metrics. Composition
registrations, explicit endpoint/scope dispatch maps and EF wiring were not
arbitrarily split to meet thresholds. No migration/schema changes were needed.

Refactoring separated bounded response-body reading, source-value presentation
and interactive VIN choice/authorized-list validation. Final metrics are supported,
with no syntax diagnostics/errors or duplicate groups in the reviewed scope.
Warnings remain intentionally documented rather than suppressed:

- The transport's bounded retry/renewal state machine and explicit transient-status
  allowlist remain cohesive despite complexity/body-length targets.
- Existing locked login/refresh sequencing, new account-identity validation and
  explicit cancellation/security inputs retain line/parameter/condition warnings.
- Fixed scope/endpoint maps, argument/partial-error policy, unit spellings and
  existing exception-category dispatch retain branch-count warnings. These are
  reviewed policies, not grounds for a plugin framework or metric-only abstraction.

CodeHealth is not a correctness/security proof. No warning-free claim is made.

## Prior authentication delivery (retained context)

The owner supplied current official authorization guidance and confirmed their
published BYO registration, available credentials, registered localhost callback,
and configured scope names. The stale sample's old issuer is not used.

- Authorization code flow with PKCE S256/state and Basic client authentication at
  the new issuer. Discovery remains pinned/validated; VCC keys never go to OAuth.
- `auth login`: protected localhost HTTPS certificate, loopback-only Kestrel,
  listener started before system browser, strict callback validation, five-minute
  total deadline, cancellation, and single-use code exchange.
- `auth login --manual`: sensitive authorization URL printed for a trusted remote
  browser; hidden full-callback prompt; no local listener/certificate required.
- `auth login --no-browser`: real HTTPS listener with printed URL for SSH tunnels.
  Default host/environment Kestrel endpoints, logging and proxy configuration are
  not inherited; callback access logs and developer error pages are not enabled.
- Hidden credential prompts or injected environment values. Terminal echo is
  disabled **before** displaying a prompt, with platform-native restoration.
  JSON/redirected login returns actionable `authorization_required` without
  prompting, HTTP, browser launch or saved login.
- CLI scope policy now supersedes the original minimal/configurable default:
  browser/manual/no-browser login requests the full fixed owner-approved list,
  including location and GET-only command discovery/accessibility.
  `VOLVO_SCOPES` is obsolete and ignored; no action-specific, unlisted or
  `offline_access` scopes are added. Existing sessions require one new
  `volvo auth login`; environment changes and refresh cannot add consent.
  Actual grants alone are persisted, with omitted metadata unknown. Broader consent
  does not guarantee vehicle feature support. Aggregated location remains opt-in,
  all resource commands remain read-only, and SDK hosts retain scope control.
- `auth refresh [--json]`: one explicit unattended attempt even with current access;
  encrypted saved app credentials, rotation persistence, metadata-only output and
  no browser/prompts. Each OAuth operation has a 30-second deadline including bodies.
- Existing encrypted EF SQLite storage, external/native/file key selection,
  persisted-provider enforcement, orphan reuse, retryable logout cleanup,
  cross-process locking, revision checks and refresh-pending safeguards retained.
  Human first-file-key warnings are now visible as well as structured JSON warnings.
- Setup/recovery documentation for desktop Linux/Windows/macOS, explicit PFX files,
  headless Debian, private SSH tunnels and owner-run acceptance checks.

## Prior authentication verification

- Baseline before this auth change: **64 tests passed**.
- `dotnet test VolvoCLI.slnx -c Release`: **97 passed**.
- New tests cover browser/manual/tunnel orchestration, credential/scope intake,
  noninteractive behavior, denial, wrong/duplicate callback parameters, timeout,
  cancellation, concurrent logout, forced refresh/rotation and no replay after loss.
- Real generated-certificate loopback HTTPS tests cover Host/path/method/state,
  duplicate delivery, private response headers, denial privacy, occupied port,
  cancellation/port release, and ignored external Kestrel endpoint configuration.
  Certificate checks include hostname/SAN, server usage, key, validity, trust,
  invalid PFX/password and unsafe file permissions. No trust roots were installed.
- `scripts/test-terminal-input.py`: real Unix PTY checks passed for first-paste
  secrecy, subsequent hidden input, Escape/Ctrl+C cancellation, no persisted state
  and restoration of terminal echo. This caught and fixed an initial echo race
  that buffer-only unit tests could not detect.
- CSharpier format/check on all task-changed C# and tests: passed.
- Isolated Core NuGet pack/restore/run with empty package cache and only a local
  feed: passed; no CLI, ASP.NET, SQLite or EF dependency leaked into Core.
- Linux x64 self-contained single-file publish: passed. Expanded JSON/SQLite smoke
  checks and PTY checks passed both locally and in Debian bookworm-slim with OS
  prerequisites but **no installed dotnet**.
- `git diff --check`: passed. No database schema change or new production project.

Windows/macOS CI is configured, including the Unix PTY script on macOS, but was
not run in this Linux environment. Windows console-mode behavior and real desktop
certificate/browser trust still need platform validation. Native vault tests use
an injected store; actual OS-vault behavior and real Debian file fallback require
owner-run acceptance. No fake response/test pass establishes Volvo compatibility.
Real callback acceptance, refresh rotation and grant lifetime remain unverified.

## Prior authentication CodeHealth review

Reviewed all changed behavioral production C# together after formatting, including
new auth/terminal/callback components and the behavioral parts of the CLI root.
Tests were formatted but excluded from metrics; declarative registrations and
server/header configuration were not metric-refactored. No migrations were changed.

Refactoring separated secret-input editing from terminal I/O, native echo lifecycle,
read-scope policy, development-certificate selection/file validation and API error
mapping. The original security safeguards were not weakened for line counts.
Final analysis has supported measurements, no syntax errors and no duplicate groups
in the reviewed scope. This is **not** a warning-free result:

- Explicit callback/trusted-destination, certificate and terminal ABI checks retain
  several independent security/platform conditions rather than hiding invariants.
- OAuth/certificate/configuration helpers retain explicit protocol inputs,
  cancellation and injected host adapters above the parameter-count target.
- Locked login/refresh sequencing and callback response/single-delivery handling
  remain cohesive despite body-length warnings (39, 31 and 36 lines respectively).
- CLI composition and exception-category dispatch retain declarative wiring and
  stable error policy; their complexity/line counts were reviewed, not arbitrarily split.

The installed analyzer uses paths before `--language csharp --format json`; its
`--` separator form failed. No suppression configuration was added. CodeHealth is
not a correctness or security proof. Current owner acceptance gates are listed
in the contract-status document; no release approval is implied.
