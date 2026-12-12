using System.Globalization;
using System.Text.Json;
using Spectre.Console;
using Volvo.Cli.Commands;

namespace Volvo.Cli.Output;

internal static class ResourceTable
{
    internal static void Write(IAnsiConsole console, VehicleReport report)
    {
        if (report.Vin is not null)
            console.WriteLine("Vehicle: " + report.Vin);
        console.WriteLine("Fetched: " + report.FetchedAt.ToString("O"));
        console.WriteLine("Source timestamps determine age; a report is not an atomic snapshot.");
        foreach (var (name, section) in report.Sections)
        {
            var title =
                name == "location"
                    ? "Last known location (longitude, latitude; age may be unknown)"
                    : name;
            var table = new Table()
                .Title(Safe(title))
                .AddColumn("Field")
                .AddColumn("Value")
                .AddColumn("Source time / status");
            if (section.Error is { } error)
                table.AddRow("Error", Safe(error.Code), "unavailable");
            else if (section.Data is { } data)
                AddRows(table, "", data);
            console.Write(table);
        }
    }

    private static void AddRows(Table table, string path, JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Object)
        {
            if (IsResourceValue(value))
            {
                AddValue(table, path, value);
                return;
            }
            foreach (var property in value.EnumerateObject())
                AddRows(
                    table,
                    path.Length == 0 ? property.Name : path + "." + property.Name,
                    property.Value
                );
        }
        else
            table.AddRow(Safe(path), Safe(value.ToString()), "unknown age");
    }

    private static bool IsResourceValue(JsonElement value) =>
        value.TryGetProperty("value", out _)
        || value.TryGetProperty("status", out _) && value.TryGetProperty("code", out _);

    private static void AddValue(Table table, string path, JsonElement field)
    {
        var display = DisplayValue(path, field);
        var time = Text(field, "timestamp") ?? Text(field, "updatedAt") ?? "unknown age";
        var status = Text(field, "status") ?? "";
        var code = Text(field, "code") ?? "";
        table.AddRow(Safe(path), Safe(display), Safe(time + " " + status + " " + code));
    }

    private static string DisplayValue(string path, JsonElement field)
    {
        field.TryGetProperty("value", out var value);
        var unit = Text(field, "unit");
        // Presentation only. JSON retains the exact source number and unit.
        if (
            path.EndsWith("chargingPower", StringComparison.Ordinal)
            && unit is "W" or "watt" or "watts"
        )
            return DisplayKilowatts(value);
        var display = value.ValueKind == JsonValueKind.Undefined ? "missing" : value.ToString();
        return unit is null ? display : display + " " + unit;
    }

    private static string DisplayKilowatts(JsonElement value) =>
        value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out var watts)
            ? (watts / 1000).ToString(CultureInfo.InvariantCulture) + " kW"
            : "unknown power";

    private static string Safe(string value) =>
        Markup.Escape(string.Concat(value.Select(c => char.IsControl(c) ? '\uFFFD' : c)));

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
