using System.Text.Json;
using System.Text.Json.Serialization;

namespace Volvo.Core.Models;

/// <summary>Unknown properties are retained for forward compatibility.</summary>
public abstract class ExtensibleResource
{
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalProperties { get; init; }
}

/// <summary>A source value, never converted to zero/false when missing. Enum values remain strings.</summary>
public sealed class ResourceValue : ExtensibleResource
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public JsonElement Value { get; init; }
    public string? Unit { get; init; }
    public string? Timestamp { get; init; }
    public string? UpdatedAt { get; init; }
    public string? Status { get; init; }
    public string? Code { get; init; }
    public string? Message { get; init; }
    public string? UnavailableReason { get; init; }
}

public sealed class VehicleList : ExtensibleResource
{
    public VehicleVin[]? Data { get; init; }
}

public sealed class VehicleVin : ExtensibleResource
{
    public string? Vin { get; init; }
}

public sealed class VehicleDetails : ExtensibleResource
{
    public string? Vin { get; init; }
    public int? ModelYear { get; init; }
    public string? Gearbox { get; init; }
    public string? FuelType { get; init; }
    public string? ExternalColour { get; init; }

    [JsonPropertyName("batteryCapacityKWH")]
    public decimal? BatteryCapacityKwh { get; init; }
    public Dictionary<string, string?>? Images { get; init; }
    public Dictionary<string, string?>? Descriptions { get; init; }
}

/// <summary>Only endpoints whose specification declares an envelope use this type.</summary>
public sealed class ResourceEnvelope<T> : ExtensibleResource
{
    public int? Status { get; init; }
    public string? OperationId { get; init; }
    public T? Data { get; init; }
}

public sealed class CommandListItem : ExtensibleResource
{
    public string? Command { get; init; }
    public string? Href { get; init; }
}

public sealed class LocationFeature : ExtensibleResource
{
    public string? Type { get; init; }
    public Dictionary<string, JsonElement>? Properties { get; init; }
    public LocationPoint? Geometry { get; init; }
}

/// <summary>GeoJSON coordinates: longitude, latitude, optional altitude. No timestamp is promised.</summary>
public sealed class LocationPoint : ExtensibleResource
{
    public string? Type { get; init; }
    public double[]? Coordinates { get; init; }
}

public sealed class EnergyState : ExtensibleResource
{
    public ResourceValue? BatteryChargeLevel { get; init; }
    public ResourceValue? ElectricRange { get; init; }
    public ResourceValue? ChargerConnectionStatus { get; init; }
    public ResourceValue? ChargingStatus { get; init; }
    public ResourceValue? ChargingType { get; init; }
    public ResourceValue? ChargerPowerStatus { get; init; }
    public ResourceValue? EstimatedChargingTimeToTargetBatteryChargeLevel { get; init; }
    public ResourceValue? TargetBatteryChargeLevel { get; init; }
    public ResourceValue? ChargingCurrentLimit { get; init; }
    public ResourceValue? ChargingPower { get; init; }
}

public sealed class EnergyCapabilities : ExtensibleResource
{
    public EnergyStateCapability? GetEnergyState { get; init; }
}

public sealed class Capability : ExtensibleResource
{
    public bool? IsSupported { get; init; }
}

public sealed class EnergyStateCapability : ExtensibleResource
{
    public bool? IsSupported { get; init; }
    public Capability? BatteryChargeLevel { get; init; }
    public Capability? ElectricRange { get; init; }
    public Capability? ChargerConnectionStatus { get; init; }
    public Capability? ChargingSystemStatus { get; init; }
    public Capability? ChargingType { get; init; }
    public Capability? ChargerPowerStatus { get; init; }
    public Capability? EstimatedChargingTimeToTargetBatteryChargeLevel { get; init; }
    public Capability? TargetBatteryChargeLevel { get; init; }
    public Capability? ChargingCurrentLimit { get; init; }
    public Capability? ChargingPower { get; init; }
}
