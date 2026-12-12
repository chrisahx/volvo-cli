# Always request all approved scopes during login

## Goal

Every interactive login requests the full scope list approved by the owner, without
requiring `VOLVO_SCOPES`. This includes location and read-only command discovery.
No unlisted scopes or `offline_access` are added. This document is a plan only;
writing it does not change login behavior.

## Approved scopes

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

## Implementation plan

### 1. Always request the full approved scope list

- Update `src/Volvo.Cli/Auth/LoginConfiguration.cs`.
- Maintain one explicit, consistently ordered list as the source of truth.
- Use that complete list for every login authorization request.
- Remove the `VOLVO_SCOPES` override so an old environment value cannot narrow or
  expand the requested scopes. Document that this environment variable is obsolete
  and no longer affects login.
- Do not add `offline_access`, action-specific scopes or any unlisted scope.

### 2. Apply the policy to every login mode

- Browser login, `auth login --manual` and `auth login --no-browser` request the
  same complete scope set.
- Preserve PKCE, state validation, callback validation and single-use exchange.
- Keep JSON/noninteractive login safeguards unchanged: no prompts, browser launch
  or authorization attempt in unsupported noninteractive modes.

### 3. Preserve permission and privacy boundaries

- Persist and report the scopes Volvo actually grants. Requesting a scope is not
  evidence that Volvo granted it.
- Preserve existing behavior when granted-scope metadata is absent: treat it as
  unknown, not as the complete requested scope set.
- Keep all resource commands read-only. Command discovery/accessibility scopes
  must not introduce remote vehicle actions.
- Continue fetching location in aggregated reports only when explicitly requested,
  even though login now requests location permission by default.
- Do not change refresh requests to try to expand an existing grant.

### 4. Update documentation and migration guidance

Update relevant scope/default guidance in:

- `README.md`
- `PLAN.md`
- `docs/authentication.md`
- `docs/commands.md`
- `docs/sdk.md`
- `docs/volvo/contract-status.md`
- `docs/implementation-status.md`

Remove instructions requiring users to export `VOLVO_SCOPES` for CLI login.
Explain that existing sessions require one new `volvo auth login` to request the
expanded permissions; exporting variables or refreshing cannot add consent.
Document that broader consent does not guarantee support for every vehicle feature.
Keep the reusable SDK host-controlled: this CLI login policy must not force SDK
consumers to request these scopes.

### 5. Test and verify

- Verify the exact approved scope set is requested when `VOLVO_SCOPES` is absent.
- Verify legacy values, including narrower, empty or unlisted scope values, cannot
  alter the fixed request.
- Verify browser, manual and no-browser login modes request the same scopes,
  without duplicates and in a consistent order.
- Assert that no unlisted scopes or `offline_access` appear in authorization URLs.
- Update tests that previously expected configurable CLI scope selection.
- Preserve coverage for actual granted-scope persistence, omitted scope metadata,
  permission failures and noninteractive behavior.
- Run the relevant tests and the full offline suite.
- Format changed C# and tests with the repository-pinned CSharpier tool, review
  eligible production changes with CodeHealth, and perform a final formatting check.

## Acceptance criteria

- `volvo auth login` requests every scope listed above without environment setup.
- Existing `VOLVO_SCOPES` values have no effect on the request.
- All supported interactive login modes use the same policy.
- Granted scopes are never fabricated, refresh does not expand permissions, and
  resource commands remain read-only.
- Location remains opt-in for aggregated reports.
- Documentation and offline verification reflect the new behavior.

## Owner validation after implementation

Run a new login to confirm Volvo accepts the complete request, inspect the granted
scopes with `volvo auth status`, and try a read such as `volvo battery`. Do not share
credentials, authorization/callback URLs or identifiable vehicle output. Offline
tests alone cannot establish real consent acceptance or vehicle compatibility.
