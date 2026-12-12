# Volvo CLI resource and field reference

This reference describes CLI resource output, not every feature of Volvo's APIs. Source JSON is preserved, including unknown properties, nulls and future enum strings. Vehicle support, permissions and provider availability vary. Do not treat the field lists below as required or exhaustive.

## Report envelope and source shapes

Resource commands return the same outer report structure. Synthetic battery example (not a live reading):

```json
{
  "data": {
    "vin": "YV1TEST1234567890",
    "fetchedAt": "2026-12-01T12:00:01Z",
    "sections": {
      "energy": {
        "fetchedAt": "2026-12-01T12:00:00Z",
        "data": {
          "batteryChargeLevel": {
            "status": "OK",
            "value": 27,
            "updatedAt": "2024-09-02T12:00:00Z",
            "unit": "percentage"
          }
        }
      }
    },
    "partial": false
  }
}
```

This deliberately old `updatedAt` illustrates why a recent fetch does not imply a fresh measurement.

| Resource / section | Payload path, starting at report root |
| --- | --- |
| `vehicles` | `.data.sections.vehicles.data.data[]` → `vin` |
| `vehicle` | `.data.sections.vehicle.data` → direct details object |
| `capabilities` | `.data.sections.capabilities.data` → direct capabilities object |
| `battery`, `charging` / `energy` | `.data.sections.energy.data` → direct Energy state object |
| `odometer`, `doors`, `windows`, `diagnostics`, `engine-diagnostics`, `engine-status`, `fuel`, `brakes`, `warnings` | `.data.sections[SECTION].data` → direct field object |
| `tyres`, `statistics`, `command-accessibility` | `.data.sections[SECTION].data.data` → fields inside provider envelope |
| `commands` | `.data.sections.commands.data.data[]` → command discovery entries |
| `location` | `.data.sections.location.data.data` → GeoJSON feature |

Use bracket indexing for hyphenated section names, for example `.data.sections["engine-status"].data`. Do not strip or add an extra `.data` uniformly: endpoints genuinely differ. Provider envelopes may also contain `status` and `operationId`, separate from field status.

`vehicles` omits report `vin`. Single-resource commands still use `sections`, not a bare resource. CLI wrapper property names are camelCase; source property names and original casing are preserved, such as `batteryCapacityKWH`.

Synthetic partial report, exit 1:

```json
{
  "data": {
    "vin": "YV1TEST1234567890",
    "fetchedAt": "2026-12-01T12:00:01Z",
    "sections": {
      "energy": {
        "fetchedAt": "2026-12-01T12:00:00Z",
        "data": {
          "chargingPower": {"status": "ERROR", "code": "NOT_SUPPORTED"}
        }
      },
      "doors": {"error": {"code": "permission_denied"}}
    },
    "partial": true
  }
}
```

Here the doors section failed. The energy request succeeded, but its power field is unsupported; neither zero power nor charging inactivity can be inferred.

## Values, timestamps and units

Many observations are objects with some of `value`, `unit`, `timestamp`, `updatedAt`, `status`, `code`, `message`, `unavailableReason`. Preserve the full object until interpreted. `value` can have different JSON types; do not assume every observation is numeric.

- Absent/null fields, missing `value`, field errors and unsupported states mean unavailable/unknown, not zero, false, closed, healthy or free.
- Status/code strings are open-ended. Unknown future values must not silently become known states. Keep field errors distinct from failed HTTP/section reads.
- Report and section `fetchedAt` are local fetch times. Source `timestamp`/`updatedAt`, when supplied, describe observations. Missing source time means unknown age. Different fields may have different ages.
- Reports are sequential, not simultaneous snapshots. Normalize source timestamps to the user's timezone when presenting dates; preserve their original meaning.
- Retain each provider unit. Convert explicitly and label conversions: 1000 W = 1 kW. Do not equate W/kW with kWh or percentage with energy. Never infer units for an unlabeled value solely from its number.
- Range and charging time are reported estimates, not guaranteed travel distance or completion times. Missing target/time values do not justify inventing estimates.

## Vehicle identity and details

`vehicles`: source `data[]` contains `vin`. No paging/date flags exist. Verify the intended vehicle from this authorized list rather than inventing identifiers.

`vehicle`: fields include `vin`, `modelYear`, `gearbox`, `fuelType`, `externalColour`, `batteryCapacityKWH`, `images`, `descriptions`. Descriptions/images may contain additional keys or URLs. A nominal battery capacity does not establish usable capacity or exact remaining kWh. Do not automatically follow image URLs.

`vehicle select VIN` is not a resource report: its result is `.data.selectedVin`. It persists a preference after authorized-membership checks and should not be used for routine one-off targeting.

## Energy state and capabilities

`battery` and `charging` are aliases for one complete state response, both in section `energy`:

| Field | Reported observation |
| --- | --- |
| `batteryChargeLevel` | Battery level, with provider unit/status. |
| `electricRange` | Estimated electric range. |
| `chargerConnectionStatus` | Charger connection, not proof of energy delivery. |
| `chargingStatus` | Reported charging state. |
| `chargingType` | Reported charging type. |
| `chargerPowerStatus` | Charger power state, distinct from numeric charging power. |
| `chargingPower` | Reported power; JSON preserves source unit, including W. |
| `estimatedChargingTimeToTargetBatteryChargeLevel` | Provider estimate of remaining time to target, with provider unit. |
| `targetBatteryChargeLevel` | Observed target; no CLI setter. |
| `chargingCurrentLimit` | Observed current limit; no CLI setter. |

`capabilities` contains `getEnergyState.isSupported` and optional field capability objects with `isSupported`. Capability names mirror the above **except** capabilities use `chargingSystemStatus`, while state uses `chargingStatus`. Missing/null capability is unknown, not false. Capability support does not guarantee a current value or sufficient permissions. These are energy capabilities, not a complete vehicle feature inventory.

## Connected Vehicle observations

The fields below are generally observation objects as described above; inspect source JSON rather than assuming a common inner envelope.

| Section | Fields / boundaries |
| --- | --- |
| `odometer` | `odometer`; cumulative distance, not period mileage. |
| `doors` | `centralLock`, `frontLeftDoor`, `frontRightDoor`, `rearLeftDoor`, `rearRightDoor`, `hood`, `tailgate`, `tankLid`. Lock state is not the same as door-open state. |
| `windows` | `frontLeftWindow`, `frontRightWindow`, `rearLeftWindow`, `rearRightWindow`, `sunroof`. |
| `tyres` (enveloped) | `frontLeft`, `frontRight`, `rearLeft`, `rearRight`; warning states, not numerical pressure. |
| `diagnostics` | `serviceWarning`, `serviceTrigger`, `engineHoursToService`, `distanceToService`, `washerFluidLevelWarning`, `timeToService`. |
| `engine-diagnostics` | `oilLevelWarning`, `engineCoolantLevelWarning`; separate from workshop/service diagnostics. |
| `engine-status` | `engineStatus`; read-only engine running state. |
| `fuel` | `fuelAmount`; amount, not distance-to-empty. |
| `brakes` | `brakeFluidLevelWarning`; not pad wear or braking performance. |
| `statistics` (enveloped) | `averageSpeed`, `distanceToEmpty`, `tripMeter1`, `tripMeter2`, `averageFuelConsumption`; no trip resets/history. |
| `warnings` | Exterior lighting warning fields listed below; not a general dashboard warning inventory. |

Modeled lighting fields: `brakeLightCenterWarning`, `brakeLightLeftWarning`, `brakeLightRightWarning`, `fogLightFrontWarning`, `fogLightRearWarning`, `positionLightFrontLeftWarning`, `positionLightFrontRightWarning`, `positionLightRearLeftWarning`, `positionLightRearRightWarning`, `highBeamLeftWarning`, `highBeamRightWarning`, `lowBeamLeftWarning`, `lowBeamRightWarning`, `daytimeRunningLightLeftWarning`, `daytimeRunningLightRightWarning`, `turnIndicationFrontLeftWarning`, `turnIndicationFrontRightWarning`, `turnIndicationRearLeftWarning`, `turnIndicationRearRightWarning`, `registrationPlateLightWarning`, `sideMarkLightsWarning`, `hazardLightsWarning`, `reverseLightsWarning`.

## Location and command discovery

`location` is an enveloped GeoJSON feature: `type`, `properties`, `geometry.type`, `geometry.coordinates`. Coordinates are `[longitude, latitude, optional altitude]`. A measurement timestamp in properties is not guaranteed. Retrieve only on explicit request; label it last known, not live tracking. Coordinates and VIN are private.

`commands` is an enveloped list of `{command, href}` entries. `command-accessibility` is an enveloped object with `availabilityStatus` (an observation object, optionally with `unavailableReason`). Neither executes actions, proves action permissions or authorizes following a returned URL. Use `volvo --help`, not `volvo commands`, for CLI discovery.

## Granted scopes and local auth status

| Command / section | Required granted scope(s) |
| --- | --- |
| vehicles, vehicle, vehicle select | `conve:vehicle_relation` |
| capabilities | `energy:capability:read` |
| battery, charging / energy | `energy:state:read` |
| location | `location:read` |
| odometer | `conve:odometer_status` |
| doors | `conve:doors_status`, `conve:lock_status` |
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

Current CLI login requests all owner-approved scopes, also including `openid` and `conve:battery_charge_level`; the latter does not add a battery GET in the supplied Connected Vehicle contract. Battery uses Energy state. `VOLVO_SCOPES` is obsolete and ignored. Owner login/consent is a separate workflow; refresh cannot expand the grant. Missing scope metadata means unknown permission; Volvo remains authoritative.

`auth status` is not a vehicle report: `.data` contains local `state`, optional `accessExpiresAt`, `refreshExpiresAt`, `scopes`, `keyProvider`, `warnings`. It does not expose credentials or establish remote access, current vehicle state or supported features. Do not inspect credential stores to fill in missing status metadata.
