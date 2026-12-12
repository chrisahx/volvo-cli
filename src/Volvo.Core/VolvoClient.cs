using System.Text.RegularExpressions;
using Volvo.Core.Models;

namespace Volvo.Core;

/// <summary>
/// Read-only Volvo APIs. The caller owns HttpClient and token persistence.
/// Use a handler with automatic redirects disabled; do not attach shared default credentials/headers.
/// </summary>
public sealed class VolvoClient
{
    private readonly VolvoTransport _transport;

    public VolvoClient(HttpClient http, IVolvoTokenProvider tokens, string apiKey)
    {
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(tokens);
        ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);
        if (apiKey.Any(char.IsControl))
            throw new ArgumentException("The API key contains invalid characters.", nameof(apiKey));
        _transport = new(http, tokens, apiKey);
    }

    public static bool IsValidVin(string vin) =>
        Regex.IsMatch(vin, "\\A[A-HJ-NPR-Z0-9]{17}\\z", RegexOptions.CultureInvariant);

    private static string VehiclePath(string api, string vin, string suffix = "")
    {
        if (!IsValidVin(vin))
            throw new ArgumentException(
                "A VIN must contain 17 uppercase letters/digits (excluding I, O and Q).",
                nameof(vin)
            );
        return api + "/vehicles/" + vin + suffix;
    }

    public Task<VolvoRead<VehicleList>> GetVehiclesAsync(CancellationToken ct = default) =>
        _transport.GetAsync<VehicleList>("connected-vehicle/v2/vehicles", ct);

    public Task<VolvoRead<VehicleDetails>> GetVehicleAsync(
        string vin,
        CancellationToken ct = default
    ) => _transport.GetAsync<VehicleDetails>(VehiclePath("connected-vehicle/v2", vin), ct);

    public Task<VolvoRead<EnergyCapabilities>> GetCapabilitiesAsync(
        string vin,
        CancellationToken ct = default
    ) =>
        _transport.GetAsync<EnergyCapabilities>(VehiclePath("energy/v2", vin, "/capabilities"), ct);

    public Task<VolvoRead<EnergyState>> GetEnergyStateAsync(
        string vin,
        CancellationToken ct = default
    ) => _transport.GetAsync<EnergyState>(VehiclePath("energy/v2", vin, "/state"), ct);

    public Task<VolvoRead<ResourceEnvelope<LocationFeature>>> GetLocationAsync(
        string vin,
        CancellationToken ct = default
    ) =>
        _transport.GetAsync<ResourceEnvelope<LocationFeature>>(
            VehiclePath("location/v1", vin, "/location"),
            ct
        );

    public Task<VolvoRead<OdometerValues>> GetOdometerAsync(
        string vin,
        CancellationToken ct = default
    ) => ConnectedAsync<OdometerValues>(vin, "/odometer", ct);

    public Task<VolvoRead<DoorsValues>> GetDoorsAsync(string vin, CancellationToken ct = default) =>
        ConnectedAsync<DoorsValues>(vin, "/doors", ct);

    public Task<VolvoRead<WindowsValues>> GetWindowsAsync(
        string vin,
        CancellationToken ct = default
    ) => ConnectedAsync<WindowsValues>(vin, "/windows", ct);

    public Task<VolvoRead<ExteriorWarnings>> GetWarningsAsync(
        string vin,
        CancellationToken ct = default
    ) => ConnectedAsync<ExteriorWarnings>(vin, "/warnings", ct);

    public Task<VolvoRead<EngineDiagnosticsValues>> GetEngineDiagnosticsAsync(
        string vin,
        CancellationToken ct = default
    ) => ConnectedAsync<EngineDiagnosticsValues>(vin, "/engine", ct);

    public Task<VolvoRead<DiagnosticValues>> GetDiagnosticsAsync(
        string vin,
        CancellationToken ct = default
    ) => ConnectedAsync<DiagnosticValues>(vin, "/diagnostics", ct);

    public Task<VolvoRead<BrakeValues>> GetBrakesAsync(
        string vin,
        CancellationToken ct = default
    ) => ConnectedAsync<BrakeValues>(vin, "/brakes", ct);

    public Task<VolvoRead<EngineStatusValues>> GetEngineStatusAsync(
        string vin,
        CancellationToken ct = default
    ) => ConnectedAsync<EngineStatusValues>(vin, "/engine-status", ct);

    public Task<VolvoRead<FuelValues>> GetFuelAsync(string vin, CancellationToken ct = default) =>
        ConnectedAsync<FuelValues>(vin, "/fuel", ct);

    public Task<VolvoRead<ResourceEnvelope<TyreValues>>> GetTyresAsync(
        string vin,
        CancellationToken ct = default
    ) =>
        _transport.GetAsync<ResourceEnvelope<TyreValues>>(
            VehiclePath("connected-vehicle/v2", vin, "/tyres"),
            ct
        );

    public Task<VolvoRead<ResourceEnvelope<StatisticValues>>> GetStatisticsAsync(
        string vin,
        CancellationToken ct = default
    ) =>
        _transport.GetAsync<ResourceEnvelope<StatisticValues>>(
            VehiclePath("connected-vehicle/v2", vin, "/statistics"),
            ct
        );

    public Task<VolvoRead<ResourceEnvelope<CommandListItem[]>>> GetCommandsAsync(
        string vin,
        CancellationToken ct = default
    ) =>
        _transport.GetAsync<ResourceEnvelope<CommandListItem[]>>(
            VehiclePath("connected-vehicle/v2", vin, "/commands"),
            ct
        );

    public Task<
        VolvoRead<ResourceEnvelope<CommandAccessibilityValues>>
    > GetCommandAccessibilityAsync(string vin, CancellationToken ct = default) =>
        _transport.GetAsync<ResourceEnvelope<CommandAccessibilityValues>>(
            VehiclePath("connected-vehicle/v2", vin, "/command-accessibility"),
            ct
        );

    private Task<VolvoRead<T>> ConnectedAsync<T>(string vin, string suffix, CancellationToken ct) =>
        _transport.GetAsync<T>(VehiclePath("connected-vehicle/v2", vin, suffix), ct);
}
