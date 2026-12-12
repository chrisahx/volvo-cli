namespace Volvo.Core.Models;

public sealed class OdometerValues : ExtensibleResource
{
    public ResourceValue? Odometer { get; init; }
}

public sealed class DoorsValues : ExtensibleResource
{
    public ResourceValue? CentralLock { get; init; }
    public ResourceValue? FrontLeftDoor { get; init; }
    public ResourceValue? FrontRightDoor { get; init; }
    public ResourceValue? RearLeftDoor { get; init; }
    public ResourceValue? RearRightDoor { get; init; }
    public ResourceValue? Hood { get; init; }
    public ResourceValue? Tailgate { get; init; }
    public ResourceValue? TankLid { get; init; }
}

public sealed class WindowsValues : ExtensibleResource
{
    public ResourceValue? FrontLeftWindow { get; init; }
    public ResourceValue? FrontRightWindow { get; init; }
    public ResourceValue? RearLeftWindow { get; init; }
    public ResourceValue? RearRightWindow { get; init; }
    public ResourceValue? Sunroof { get; init; }
}

public sealed class ExteriorWarnings : ExtensibleResource
{
    public ResourceValue? BrakeLightCenterWarning { get; init; }
    public ResourceValue? BrakeLightLeftWarning { get; init; }
    public ResourceValue? BrakeLightRightWarning { get; init; }
    public ResourceValue? FogLightFrontWarning { get; init; }
    public ResourceValue? FogLightRearWarning { get; init; }
    public ResourceValue? PositionLightFrontLeftWarning { get; init; }
    public ResourceValue? PositionLightFrontRightWarning { get; init; }
    public ResourceValue? PositionLightRearLeftWarning { get; init; }
    public ResourceValue? PositionLightRearRightWarning { get; init; }
    public ResourceValue? HighBeamLeftWarning { get; init; }
    public ResourceValue? HighBeamRightWarning { get; init; }
    public ResourceValue? LowBeamLeftWarning { get; init; }
    public ResourceValue? LowBeamRightWarning { get; init; }
    public ResourceValue? DaytimeRunningLightLeftWarning { get; init; }
    public ResourceValue? DaytimeRunningLightRightWarning { get; init; }
    public ResourceValue? TurnIndicationFrontLeftWarning { get; init; }
    public ResourceValue? TurnIndicationFrontRightWarning { get; init; }
    public ResourceValue? TurnIndicationRearLeftWarning { get; init; }
    public ResourceValue? TurnIndicationRearRightWarning { get; init; }
    public ResourceValue? RegistrationPlateLightWarning { get; init; }
    public ResourceValue? SideMarkLightsWarning { get; init; }
    public ResourceValue? HazardLightsWarning { get; init; }
    public ResourceValue? ReverseLightsWarning { get; init; }
}

public sealed class EngineDiagnosticsValues : ExtensibleResource
{
    public ResourceValue? OilLevelWarning { get; init; }
    public ResourceValue? EngineCoolantLevelWarning { get; init; }
}

public sealed class DiagnosticValues : ExtensibleResource
{
    public ResourceValue? ServiceWarning { get; init; }
    public ResourceValue? ServiceTrigger { get; init; }
    public ResourceValue? EngineHoursToService { get; init; }
    public ResourceValue? DistanceToService { get; init; }
    public ResourceValue? WasherFluidLevelWarning { get; init; }
    public ResourceValue? TimeToService { get; init; }
}

public sealed class BrakeValues : ExtensibleResource
{
    public ResourceValue? BrakeFluidLevelWarning { get; init; }
}

public sealed class EngineStatusValues : ExtensibleResource
{
    public ResourceValue? EngineStatus { get; init; }
}

public sealed class FuelValues : ExtensibleResource
{
    public ResourceValue? FuelAmount { get; init; }
}

/// <summary>Tyre warning states, not numerical pressure.</summary>
public sealed class TyreValues : ExtensibleResource
{
    public ResourceValue? FrontLeft { get; init; }
    public ResourceValue? FrontRight { get; init; }
    public ResourceValue? RearLeft { get; init; }
    public ResourceValue? RearRight { get; init; }
}

public sealed class StatisticValues : ExtensibleResource
{
    public ResourceValue? AverageSpeed { get; init; }
    public ResourceValue? DistanceToEmpty { get; init; }
    public ResourceValue? TripMeter1 { get; init; }
    public ResourceValue? TripMeter2 { get; init; }
    public ResourceValue? AverageFuelConsumption { get; init; }
}

public sealed class CommandAccessibilityValues : ExtensibleResource
{
    public ResourceValue? AvailabilityStatus { get; init; }
}
