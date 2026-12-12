using System.Text.Json;
using Volvo.Cli.Auth;
using Volvo.Cli.Storage;
using Volvo.Core;

namespace Volvo.Cli.Commands;

internal sealed record ReadSection(
    DateTimeOffset? FetchedAt = null,
    JsonElement? Data = null,
    SectionError? Error = null
);

internal sealed record SectionError(
    string Code,
    string? RequestId = null,
    double? RetryAfterSeconds = null
);

internal sealed record VehicleReport(
    string? Vin,
    DateTimeOffset FetchedAt,
    Dictionary<string, ReadSection> Sections
)
{
    public bool Partial => Sections.Values.Any(s => s.Error is not null);
}

internal sealed class TelemetrySession(
    LocalAuth auth,
    VehicleSelection selection,
    HttpClient http,
    Func<string[], CancellationToken, Task<string>>? chooseVehicle = null
)
{
    private VolvoClient? _client;
    private string[]? _scopes;
    private Guid _identity;

    internal async Task InitializeAsync(CancellationToken ct)
    {
        var config = await auth.ResourceConfigurationAsync(ct);
        _client = new VolvoClient(http, auth.ForAccount(config.Identity), config.ApiKey);
        _scopes = config.Scopes;
        _identity = config.Identity;
    }

    internal void RequireScopes(params string[] scopes)
    {
        // Missing scope metadata is unknown, not a fabricated grant; Volvo remains authoritative.
        if (
            _scopes is not null
            && scopes.Any(scope => !_scopes.Contains(scope, StringComparer.Ordinal))
        )
            throw new AuthFlowException(
                "scope_required",
                "This read needs additional consent. Run volvo auth login again to request all approved scopes; Volvo determines the permissions granted.",
                3
            );
    }

    internal async Task<ReadSection> VehiclesAsync(CancellationToken ct)
    {
        RequireScopes("conve:vehicle_relation");
        return Section(await _client!.GetVehiclesAsync(ct));
    }

    internal async Task<string> ResolveVinAsync(string? explicitVin, CancellationToken ct)
    {
        if (explicitVin is not null)
            return ValidateVin(explicitVin);
        var saved = await selection.GetAsync(_identity, ct);
        if (saved is not null)
            return ValidateVin(saved);
        return await ChooseAuthorizedVinAsync(await AuthorizedVinsAsync(ct), ct);
    }

    private async Task<string> ChooseAuthorizedVinAsync(string[] vehicles, CancellationToken ct)
    {
        if (vehicles.Length == 1)
            return vehicles[0];
        if (vehicles.Length > 1 && chooseVehicle is not null)
        {
            var chosen = await chooseVehicle(vehicles, ct);
            if (!vehicles.Contains(chosen, StringComparer.Ordinal))
                throw new AuthFlowException("invalid_vin", "The selected VIN was not offered.", 2);
            return chosen;
        }
        throw new AuthFlowException(
            "vehicle_selection_required",
            "Specify --vin VIN or run volvo vehicle select VIN. No vehicle is selected automatically when there are zero or multiple vehicles.",
            2
        );
    }

    internal async Task SelectAsync(string vin, CancellationToken ct)
    {
        ValidateVin(vin);
        var vehicles = await AuthorizedVinsAsync(ct);
        if (!vehicles.Contains(vin, StringComparer.Ordinal))
            throw new AuthFlowException(
                "vehicle_not_authorized",
                "The VIN is not in this account's authorized vehicle list.",
                2
            );
        await selection.SaveAsync(_identity, vin, ct);
    }

    private async Task<string[]> AuthorizedVinsAsync(CancellationToken ct)
    {
        RequireScopes("conve:vehicle_relation");
        var vehicles = (await _client!.GetVehiclesAsync(ct)).Data.Data;
        if (vehicles is null || vehicles.Any(v => v.Vin is null || !VolvoClient.IsValidVin(v.Vin)))
            throw new VolvoApiException(null, "invalid_response");
        return vehicles.Select(v => v.Vin!).Distinct(StringComparer.Ordinal).ToArray();
    }

    private static string ValidateVin(string vin)
    {
        if (!VolvoClient.IsValidVin(vin))
            throw new AuthFlowException(
                "invalid_vin",
                "VIN must be 17 uppercase letters/digits, excluding I, O and Q.",
                2
            );
        return vin;
    }

    internal async Task<ReadSection> ReadAsync(string section, string vin, CancellationToken ct)
    {
        var client = _client!;
        return section switch
        {
            "vehicle" => Section(await client.GetVehicleAsync(vin, ct)),
            "capabilities" => Section(await client.GetCapabilitiesAsync(vin, ct)),
            "energy" => Section(await client.GetEnergyStateAsync(vin, ct)),
            "location" => Section(await client.GetLocationAsync(vin, ct)),
            "odometer" => Section(await client.GetOdometerAsync(vin, ct)),
            "doors" => Section(await client.GetDoorsAsync(vin, ct)),
            "windows" => Section(await client.GetWindowsAsync(vin, ct)),
            "tyres" => Section(await client.GetTyresAsync(vin, ct)),
            "diagnostics" => Section(await client.GetDiagnosticsAsync(vin, ct)),
            "engine-diagnostics" => Section(await client.GetEngineDiagnosticsAsync(vin, ct)),
            "engine-status" => Section(await client.GetEngineStatusAsync(vin, ct)),
            "fuel" => Section(await client.GetFuelAsync(vin, ct)),
            "brakes" => Section(await client.GetBrakesAsync(vin, ct)),
            "warnings" => Section(await client.GetWarningsAsync(vin, ct)),
            "statistics" => Section(await client.GetStatisticsAsync(vin, ct)),
            "commands" => Section(await client.GetCommandsAsync(vin, ct)),
            "command-accessibility" => Section(await client.GetCommandAccessibilityAsync(vin, ct)),
            _ => throw new AuthFlowException("invalid_section", "Unknown report section.", 2),
        };
    }

    private static ReadSection Section<T>(VolvoRead<T> read) => new(read.FetchedAt, read.Source);
}
