# Clear, complete CLI help

## Goal

Make `volvo --help` and every command/subcommand's `--help` useful without reading
source code or external documentation. Explain what commands read or change,
which options actually apply, relevant defaults, and practical examples.
This document is a plan only; it does not change command behavior or help output.

## Problems confirmed in the current implementation

- Most resource descriptions are generated as “Read <name>; no vehicle actions,”
  without explaining the data or its limitations.
- Shared `ReadSettings` exposes `--sections` on location and other individual
  reads, although execution rejects it outside `status`.
- `--json` is processed outside Spectre's settings and is absent from ordinary
  option listings despite being supported.
- VIN selection precedence, status section choices and useful examples are not
  available where users need them.
- Branch/default-command help needs explicit inspection: `vehicle` both reads
  details and contains `select`; `auth` groups four different operations.

## 1. Inventory every help surface

Inspect registrations, settings, execution policies and existing documentation.
Capture baseline output for:

- Root: `volvo --help` (also inspect no-argument behavior).
- Branch/default read: `vehicle --help`; subcommand: `vehicle select --help`.
- Authentication: `auth --help`, `auth login --help`, `auth refresh --help`,
  `auth status --help`, `auth logout --help`.
- Vehicle list and individual reads: `vehicles`, `capabilities`, `battery`,
  `charging`, `location`, `odometer`, `doors`, `windows`, `tyres`, `diagnostics`,
  `engine-diagnostics`, `engine-status`, `fuel`, `brakes`, `warnings`, `statistics`,
  `commands`, `command-accessibility`.
- Aggregation: `status --help`.

Record each command's description, arguments, options, defaults, examples and
constraints. Compare the inventory with registrations so no command is missed.
Inspect pinned Spectre.Console.Cli APIs before choosing how to render examples,
long descriptions and shared/global options. Prefer built-in features; do not
introduce a custom help framework unless required by a verified limitation.

## 2. Establish help-writing conventions

For each command provide:

1. A distinct, plain-language summary of its purpose.
2. A short explanation of important behavior or limitations, where relevant.
3. Applicable options/arguments only, with defaults, precedence and constraints.
4. At least one copyable example; additional examples for multi-mode commands.
5. A concise next step or related command when it helps discovery.

Keep root summaries short; put operational details in command-level help. Avoid
promising fields, freshness, vehicle support or permission that Volvo does not
guarantee. Use consistent terminology for last-known data, saved vehicle selection,
local authentication metadata and granted permissions. Do not copy real VINs,
coordinates, credentials, authorization URLs or identifiable output into examples.

## 3. Correct option ownership and discoverability

Primary files: `src/Volvo.Cli/CliApplication.cs`,
`src/Volvo.Cli/Commands/ReadCommands.cs`, and
`src/Volvo.Cli/Commands/AuthCommands.cs`.

- Separate individual-read settings (`--vin`) from status settings (`--vin` and
  `--sections`). Register an appropriate status command/settings type without
  duplicating resource-fetching logic.
- `location --help` and every other individual read must omit `--sections`.
- Preserve rejection of `--sections` on non-status commands; do not silently ignore
  it or introduce new support accidentally.
- Make `--json` discoverable at root, branch and applicable command help using the
  framework's supported mechanism where possible. Retain its current global
  placement, `--` delimiter handling and JSON envelope/noninteractive semantics.
  Do not naively add settings that conflict with the existing argument preprocessor.
- Describe `<VIN>` for `vehicle select`: saves an authorized vehicle for future
  reads, requires account membership and does not change anything in the vehicle.
- Explain `--vin`: overrides saved selection; otherwise use saved selection, then
  the sole authorized vehicle. Interactive multiple-vehicle choice is temporary;
  JSON/redirected mode requires an unambiguous VIN/selection.
- Document `--manual` and `--no-browser` accurately and mark them mutually
  exclusive. Keep generated help/version options accurate.

## 4. Write command-specific explanations and examples

### Root, vehicles and vehicle selection

Explain the read-only CLI, how to start with `auth login` and `vehicles`, the
`vehicle` default read versus `vehicle select`, and where to find command help.
Clarify that `commands` means Volvo's read-only command-discovery endpoint, not
CLI command help.

### Authentication

- `login`: interactive consent, secure local persistence, full approved scope
  request, hidden credential inputs, and browser/manual/tunnel modes. Mention
  certificate prerequisites for listener modes and link to setup documentation.
  Explain that `--json`/redirected login cannot perform initial consent.
- `refresh`: one unattended attempt using saved credentials, rotating token
  persistence, metadata-only output and no expansion of consent.
- `auth status`: local metadata, not a live authentication check. Distinguish access
  expiry from provider-reported refresh expiry; unknown expiry is not unlimited.
  Do not promise a fixed refresh lifetime or extension on renewal.
- `logout`: local removal/managed-key cleanup, not remote Volvo revocation.

### Resource reads

Replace generated descriptions with explicit, reviewed wording for every command:

- `capabilities`: reported energy/charging capabilities, not a guarantee of all
  vehicle features.
- `battery` and `charging`: both currently read Energy state; explain their shared
  backing data rather than implying distinct endpoints or mutation.
- `location`: private, last-known position; GeoJSON order is longitude, latitude
  (optional altitude). Not live tracking; a measurement timestamp is not guaranteed.
- `odometer`: reported distance, retaining provider units and source timestamps.
- `doors`: door/central-lock states; `windows`: window states.
- `tyres`: reported warning states, not numerical tyre pressures.
- `diagnostics` versus `engine-diagnostics`: distinguish workshop diagnostics from
  engine diagnostics; `engine-status` is a separate read.
- `fuel`, `brakes`, `warnings`, `statistics`: describe actual supplied-contract
  fields and limitations after inspecting models/specifications; do not guess.
- `commands` and `command-accessibility`: discovery/availability only; never execute
  returned actions or follow action links.

Keep explanations aligned with actual output: do not claim that battery and
charging already filter Energy state differently if they do not.

### Aggregated status

- Explain the default `energy,doors,odometer` sections.
- List every accepted section name from `ReadPolicy`, including `vehicle`,
  `capabilities`, `energy`, `location` and the Connected Vehicle read sections.
  Distinguish section names from CLI commands (`energy`, not `battery/charging`).
- State that `--sections` replaces the default list, uses comma-separated names,
  trims whitespace and reads duplicates only once.
- Explain partial results/exit 1 and sequential, non-atomic observations.
- Location remains opt-in; login consent alone never adds it to a report.

### Illustrative target for location help

Exact layout depends on Spectre's supported help features:

```text
DESCRIPTION:
    Read the vehicle's last-known position. This is private location data,
    not live tracking; a measurement timestamp may be unavailable.
    Coordinates use longitude, latitude order, with optional altitude.

USAGE:
    volvo location [OPTIONS]

OPTIONS:
    -h, --help         Show help information.
        --vin <VIN>   Read this VIN instead of the saved vehicle selection.
        --json        Write structured JSON without interactive prompts.

EXAMPLES:
    volvo location
    volvo location --vin YV1TEST1234567890 --json
```

Include the full VIN-selection fallback explanation in shared read help prose,
without making each options table unnecessarily wide.

## 5. Align reference documentation

Update `README.md`, `docs/commands.md` and `docs/authentication.md` to match the
improved help and applicable options. Update SDK documentation only if it contains
affected CLI examples; do not change the reusable SDK's host-controlled behavior.
Document exit codes and shared JSON/privacy semantics in the command reference;
surface concise command-specific warnings in help rather than copying the entire
manual into every description. Record delivery/verification in
`docs/implementation-status.md` when implemented.

## 6. Add offline help regression tests

- Exercise root, both branches, every registered command and every subcommand.
  Ensure the test inventory stays synchronized with command registration without
  adding a production plugin/metadata framework solely for tests.
- Assert successful help output, meaningful command-specific text, relevant usage
  and examples. Prefer semantic assertions; avoid brittle terminal-wrap snapshots
  unless width/ANSI are controlled.
- Assert `--sections` appears only in status help and includes the real defaults
  and complete valid-section list. Verify non-status usage remains rejected.
- Assert `--vin`, positional VIN, login-only options and `--json` appear only where
  supported, with required constraints/selection rules.
- Verify nested `vehicle` and `auth` help remains discoverable, including the
  default `vehicle` read alongside `vehicle select`.
- Verify ordinary help and `--json --help` preserve existing output contracts;
  test representative global-option placements and delimiter behavior.
- Ensure help never prompts, launches a browser, starts a callback listener, sends
  HTTP, creates a saved login/database/key/certificate or needs credentials.
- Preserve existing login safeguards, fixed-scope policy, granted metadata,
  refresh, permission, read-only resource behavior and opt-in report location.

## 7. Verify and review

- Establish the current build/test baseline and preserve unrelated worktree edits.
- Run focused help/argument tests, then the full Release offline .NET suite.
- Run relevant offline Python, PTY and SDK package checks if affected.
- Manually inspect root, branch and representative long help at narrow and normal
  terminal widths, including location, status and login. Check examples are valid.
- Format changed C# and tests with repository-pinned CSharpier; review eligible
  changed production behavior with CodeHealth per the repository skill. Do not
  metric-refactor declarative registrations/help maps. Finish with formatter and
  whitespace checks, and report skipped checks or justified warnings honestly.

## Acceptance criteria

- Every registered command/subcommand has clear, accurate, distinct help and at
  least one useful example, directly or through explicitly shared guidance.
- Users can discover authentication, selection, JSON output and status sections
  without reading source code.
- Individual read help never advertises status-only options.
- Help describes real behavior and limitations without claiming live compatibility,
  freshness, guaranteed consent, remote actions or fixed token lifetimes.
- Offline tests cover the complete command tree and side-effect-free help.
- No new vehicle features, consent policy, SDK policy or output schema are introduced
  as part of this help improvement.
