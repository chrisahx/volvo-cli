# Read-only commands and agent contract

All commands accept `--json`. Authentication setup is in [authentication.md](authentication.md).
No command invokes a vehicle action, follows a returned `href`, polls, or stores telemetry.

## Finding help

`volvo` with no arguments shows root help, just like `volvo --help`. Start with
`volvo auth login` and `volvo vehicles`. Every command/branch supports `--help`
without credentials or local state and includes copyable synthetic examples:

```sh
volvo vehicle --help
volvo vehicle select --help
volvo auth --help
volvo auth login --help
volvo location --help
volvo status --help
```

Help uses short root summaries, command-specific limitations, applicable options
and examples. Shared read guidance explains VIN precedence and last-known data.
`vehicle` without a subcommand reads details; `vehicle select <VIN>` saves an
authorized selection locally and changes nothing in the vehicle. Only resource
reads (including `vehicle` and `status`) accept `--vin`; `vehicles`, selection and
authentication do not. Only `status` accepts `--sections`. Login alone accepts
`--manual` and `--no-browser`, which are mutually exclusive. Spectre generates
help options and the root version option; `--json` is a preprocessed global flag,
shown separately in help without duplicating parser settings.

## Read commands

```text
volvo vehicles
volvo vehicle [--vin VIN]
volvo vehicle select VIN
volvo capabilities [--vin VIN]
volvo battery [--vin VIN]
volvo charging [--vin VIN]
volvo location [--vin VIN]
volvo odometer [--vin VIN]
volvo status [--vin VIN] [--sections energy,doors,odometer]
volvo doors|windows|tyres|diagnostics|engine-diagnostics|engine-status [--vin VIN]
volvo fuel|brakes|warnings|statistics [--vin VIN]
volvo commands|command-accessibility [--vin VIN]
```

`commands` reads Volvo's command-discovery endpoint (not CLI command help);
`command-accessibility` reads availability.
They **do not execute** any of those commands. VOC subscription and action-specific
endpoints are excluded. The supplied Connected Vehicle specification does not
contain a battery-charge-level GET; battery/charging use Energy v2 state instead.

### Data and limitations

These are provider-reported, last-known observations, not live monitoring or a
vehicle inspection. Fields may be absent, unsupported or unavailable due to
vehicle support or granted permissions. Provider units and source timestamps are
retained; a missing timestamp means unknown age, not fresh data.

| Command | Data read / limitation |
|---|---|
| `vehicles` | Authorized account vehicle list; does not select a vehicle. |
| `vehicle` | Details such as model and powertrain information where supplied. |
| `capabilities` | Reported energy/charging capabilities, not all vehicle features. |
| `battery`, `charging` | The same complete Energy state response; neither filters it or mutates charging. |
| `location` | Private last-known position, not tracking; longitude, latitude, optional altitude. Measurement timestamp is not guaranteed. |
| `odometer` | Reported distance with provider units/timestamps, not a live counter. |
| `doors` | Door, central-lock, hood, tailgate and tank-lid states where supplied. |
| `windows` | Window/sunroof states where supplied. |
| `tyres` | Per-wheel warning states, not numerical tyre pressures. |
| `diagnostics` | Workshop service warning/trigger, time/distance/engine hours to service, washer-fluid warning. |
| `engine-diagnostics` | Oil-level and engine-coolant-level warnings, not workshop/service diagnostics. |
| `engine-status` | Separate engine running-state read, never start/stop. |
| `fuel` | Fuel amount, not range; retains provider units. |
| `brakes` | Brake-fluid-level warning, not pad wear or braking performance. |
| `warnings` | Exterior lighting warnings, not every dashboard/safety warning. |
| `statistics` | Average speed, distance to empty, trip meters 1/2, average fuel consumption; no resets or live calculations. |
| `commands` | Volvo command discovery only; does not guarantee availability/permission. |
| `command-accessibility` | Availability status and unavailable reason where supplied, not a permission guarantee. |
| `status` | Sequential aggregation of requested sections; partial results survive section failures. |

## Scopes

Every CLI login mode requests the full owner-approved list below, in this order.
`VOLVO_SCOPES` is obsolete and ignored; no `offline_access`, action-specific or
unlisted scopes are added. Existing sessions require one new `volvo auth login`
to request expanded permissions. Environment changes and refresh cannot add
consent. Volvo's actual grant and vehicle capabilities still govern feature access.

```text
openid
conve:battery_charge_level
conve:brake_status
conve:command_accessibility
conve:commands
conve:diagnostics_engine_status
conve:diagnostics_workshop
conve:doors_status
conve:engine_status
conve:fuel_status
conve:lock_status
conve:odometer_status
conve:trip_statistics
conve:tyre_status
conve:vehicle_relation
conve:warnings
conve:windows_status
energy:capability:read
energy:state:read
location:read
```

`conve:battery_charge_level` is approved and requested, but the supplied contract
has no corresponding battery GET; battery reads use Energy state. Broader consent
does not add remote actions or automatically fetch location in aggregated reports.

| Command / status section | Required granted scope(s) |
|---|---|
| vehicles, vehicle, vehicle select | `conve:vehicle_relation` |
| capabilities | `energy:capability:read` |
| battery, charging / energy | `energy:state:read` |
| location | `location:read` |
| odometer | `conve:odometer_status` |
| doors (includes central lock) | `conve:doors_status`, `conve:lock_status` |
| windows | `conve:windows_status` |
| tyres | `conve:tyre_status` |
| diagnostics | `conve:diagnostics_workshop` |
| engine-diagnostics | `conve:diagnostics_engine_status` |
| engine-status | `conve:engine_status` |
| fuel | `conve:fuel_status` |
| brakes | `conve:brake_status` |
| warnings | `conve:warnings` |
| statistics | `conve:trip_statistics` |
| commands | `conve:commands` |
| command-accessibility | `conve:command_accessibility` |

For example:

```sh
volvo auth login --manual
volvo vehicles --json
volvo vehicle select YOUR_17_CHARACTER_VIN
volvo battery --json
volvo status --sections energy,odometer --json
```

VIN precedence: explicit `--vin`, persisted selection, sole authorized vehicle.
Multiple vehicles prompt for a one-read choice **only** on an interactive terminal;
JSON/redirected mode returns `vehicle_selection_required`, exit 2. Selecting a
persistent VIN requires membership in the current account's vehicle list. Login
and logout clear selection. VINs are uppercase, 17 characters, excluding I/O/Q.

If returned granted scopes are known, missing scope consent fails before the
resource request. Missing scope metadata means **unknown**, not an invented grant;
Volvo decides permission. The supplied exports do not contain complete OAuth
security declarations; the mapping above is conservative (both door/lock scopes
for their shared endpoint). Owner-run permission checks remain required.

## JSON and exit codes

One JSON object is written to stdout, with `data` or `error`. No prompts, ANSI,
progress, or diagnostic stderr. Help/version use `data.text`, including
`volvo --json location --help`. `--json` may appear anywhere **before** the `--`
end-of-options delimiter; occurrences after that delimiter are not global flags.
It does not automate initial login consent. Human help retains normal terminal
formatting; requesting help never runs the selected command.

A synthetic example:

```json
{"data":{"vin":"YV1TEST1234567890","fetchedAt":"2026-12-01T12:00:01Z","sections":{"energy":{"fetchedAt":"2026-12-01T12:00:00Z","data":{"batteryChargeLevel":{"status":"OK","value":27,"updatedAt":"2024-09-02T12:00:00Z","unit":"percentage"}}}},"partial":false}}
```

Each section's `data` is the **original API object**, not a normalized common wire
envelope: Connected Vehicle has both direct objects and envelopes; Location has
`data.geometry.coordinates`; Energy has direct per-field results. Source null,
missing fields, future enum strings, units, field errors and timestamps survive.
`fetchedAt` is the local fetch time, **not** the measurement time. Missing source
timestamps mean unknown age. Evaluate source age in your agent before acting.
Tyre values are warning states, not numerical pressure.

`battery` and `charging` each make one state GET; no implicit capability GET.
`capabilities` uses `getEnergyState.chargingSystemStatus`, while the state response
uses `chargingStatus` (the export names genuinely differ).
Human charging power in W/watt/watts is shown as kW; JSON preserves source watts.
Location is labeled **last known location**, longitude then latitude, with optional
altitude. The export does not guarantee a measurement timestamp in properties.

`status` defaults to `energy,doors,odometer` (doors includes central locks).
`--sections` is status-only: it replaces the default list, uses comma-separated
names, trims whitespace and reads duplicates only once. The complete valid list is:

```text
vehicle,capabilities,energy,location,odometer,doors,windows,tyres,diagnostics,engine-diagnostics,engine-status,fuel,brakes,warnings,statistics,commands,command-accessibility
```

Use the section name `energy`, not the CLI command names `battery` or `charging`.
Empty or unknown section selections are rejected.
Location is never fetched unless explicitly requested. Reports are sequential,
non-atomic observations, not a simultaneous snapshot. Failed requested sections
have `error.code` instead of `data`, other sections survive, `partial` is true,
and exit is 1. Valid field `NOT_SUPPORTED` results are not HTTP failures.

Exit codes: 0 success, 2 arguments/selection, 3 authentication/permission, 1 other
operational/API/partial failure. Top-level errors contain stable `code` and safe
`message`, plus optional `requestId` (validated trace ID) and `retryAfterSeconds`;
partial section errors carry the same optional API metadata. API response bodies
are never used as diagnostic error text. Examples:
`invalid_vin`, `vehicle_selection_required`, `scope_required`, `login_required`,
`permission_denied`, `rate_limited`, `request_timeout`, `invalid_response`.

Resource GETs have a 30-second total deadline, a four-request budget shared by
transient retries and one rejection-aware renewal, Retry-After support and bounded
jittered backoff. A Retry-After beyond the deadline is returned as an API failure
with guidance immediately, without an early retry. No mutation/code-exchange/refresh is automatically replayed.
Repeated 401 means login is required; repeated 403 needs permission/app inspection.

VIN and location outputs are private. Do not send live output or credentials to
public logs, issue trackers, CI artifacts or chat. No live compatibility claim is
made by the synthetic examples or offline tests.
