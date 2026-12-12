using System.ComponentModel;
using Spectre.Console.Cli;
using Volvo.Cli.Auth;
using Volvo.Cli.Output;
using Volvo.Core;

namespace Volvo.Cli.Commands;

internal class ReadSettings : CommandSettings
{
    [CommandOption("--vin <VIN>")]
    [Description("Read this VIN instead of the saved vehicle selection.")]
    public string? Vin { get; init; }
}

internal sealed class StatusSettings : ReadSettings
{
    [CommandOption("--sections <SECTIONS>")]
    [Description(
        "Status only: comma-separated sections. Default: energy,doors,odometer. Location is opt-in."
    )]
    public string? Sections { get; init; }
}

internal static class ReadPolicy
{
    internal static string[] Scopes(string section) =>
        section switch
        {
            "vehicle" => ["conve:vehicle_relation"],
            "capabilities" => ["energy:capability:read"],
            "energy" => ["energy:state:read"],
            "location" => ["location:read"],
            "odometer" => ["conve:odometer_status"],
            "doors" => ["conve:doors_status", "conve:lock_status"],
            "windows" => ["conve:windows_status"],
            "tyres" => ["conve:tyre_status"],
            "diagnostics" => ["conve:diagnostics_workshop"],
            "engine-diagnostics" => ["conve:diagnostics_engine_status"],
            "engine-status" => ["conve:engine_status"],
            "fuel" => ["conve:fuel_status"],
            "brakes" => ["conve:brake_status"],
            "warnings" => ["conve:warnings"],
            "statistics" => ["conve:trip_statistics"],
            "commands" => ["conve:commands"],
            "command-accessibility" => ["conve:command_accessibility"],
            _ => throw new AuthFlowException(
                "invalid_section",
                "Unknown report section. See docs/commands.md.",
                2
            ),
        };

    internal static string[] Sections(string command, string? requested)
    {
        if (command != "status" && requested is not null)
            throw new AuthFlowException(
                "invalid_arguments",
                "--sections is only valid for status.",
                2
            );
        var sections =
            command == "status"
                ? (requested ?? "energy,doors,odometer").Split(
                    ',',
                    StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries
                )
                : [command is "battery" or "charging" ? "energy" : command];
        if (sections.Length == 0)
            throw new AuthFlowException(
                "invalid_section",
                "Select at least one status section.",
                2
            );
        foreach (var section in sections)
            _ = Scopes(section);
        return sections.Distinct(StringComparer.Ordinal).ToArray();
    }
}

internal class ReadCommand<TSettings>(TelemetrySession session, CommandOutput output)
    : AsyncCommand<TSettings>
    where TSettings : ReadSettings
{
    public override Task<int> ExecuteAsync(
        CommandContext context,
        TSettings settings,
        CancellationToken ct
    ) => ExecuteReadAsync(context.Name, settings, ct);

    protected async Task<int> ExecuteReadAsync(
        string command,
        ReadSettings settings,
        CancellationToken ct
    )
    {
        var sections = ReadPolicy.Sections(command, (settings as StatusSettings)?.Sections);
        await session.InitializeAsync(ct);
        var vin = await session.ResolveVinAsync(settings.Vin, ct);
        var results = new Dictionary<string, ReadSection>();
        foreach (var section in sections)
        {
            try
            {
                session.RequireScopes(ReadPolicy.Scopes(section));
                results.Add(section, await session.ReadAsync(section, vin, ct));
            }
            catch (VolvoApiException ex) when (command == "status")
            {
                results.Add(
                    section,
                    new(Error: new(ex.ErrorCode, ex.RequestId, ex.RetryAfter?.TotalSeconds))
                );
            }
            catch (AuthFlowException ex) when (command == "status")
            {
                results.Add(section, new(Error: new(ex.Code)));
            }
            catch (LoginRequiredException) when (command == "status")
            {
                results.Add(section, new(Error: new("login_required")));
            }
        }
        var report = new VehicleReport(vin, DateTimeOffset.UtcNow, results);
        return output.Data(report, report.Partial ? 1 : 0);
    }
}

internal sealed class ReadCommand(TelemetrySession session, CommandOutput output)
    : ReadCommand<ReadSettings>(session, output);

internal sealed class StatusCommand(TelemetrySession session, CommandOutput output)
    : ReadCommand<StatusSettings>(session, output);

internal sealed class VehicleCommand(TelemetrySession session, CommandOutput output)
    : ReadCommand<ReadSettings>(session, output)
{
    public override Task<int> ExecuteAsync(
        CommandContext context,
        ReadSettings settings,
        CancellationToken ct
    ) => ExecuteReadAsync("vehicle", settings, ct);
}

internal sealed class VehiclesCommand(TelemetrySession session, CommandOutput output) : AsyncCommand
{
    public override async Task<int> ExecuteAsync(CommandContext context, CancellationToken ct)
    {
        await session.InitializeAsync(ct);
        var vehicles = await session.VehiclesAsync(ct);
        return output.Data(
            new VehicleReport(null, DateTimeOffset.UtcNow, new() { ["vehicles"] = vehicles })
        );
    }
}

internal sealed class SelectSettings : CommandSettings
{
    [CommandArgument(0, "<VIN>")]
    [Description(
        "Authorized account VIN to save for future reads; changes nothing in the vehicle."
    )]
    public required string Vin { get; init; }
}

internal sealed class SelectVehicle(TelemetrySession session, CommandOutput output)
    : AsyncCommand<SelectSettings>
{
    public override async Task<int> ExecuteAsync(
        CommandContext context,
        SelectSettings settings,
        CancellationToken ct
    )
    {
        await session.InitializeAsync(ct);
        await session.SelectAsync(settings.Vin, ct);
        return output.Data(new { selectedVin = settings.Vin });
    }
}
