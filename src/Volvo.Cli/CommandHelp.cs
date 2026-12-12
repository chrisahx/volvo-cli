using Spectre.Console;
using Spectre.Console.Cli;
using Spectre.Console.Cli.Help;
using Spectre.Console.Rendering;

namespace Volvo.Cli;

// Keep Spectre's usage, argument tables, command discovery and examples. Only
// supplement prose and the global flag consumed before Spectre parses arguments.
internal sealed class CommandHelp(ICommandAppSettings settings) : HelpProvider(settings)
{
    internal const string Selection =
        "VIN selection: --vin overrides saved selection; otherwise use saved selection, then the sole authorized vehicle. "
        + "An interactive multiple-vehicle choice is temporary. JSON/redirected mode requires an unambiguous VIN or saved selection. "
        + "Use volvo vehicle select to save a selection. Returned fields and granted permissions depend on Volvo and the vehicle; "
        + "last-known data is not guaranteed fresh. Local fetch time is not measurement time; missing source timestamps mean unknown age.";

    internal static readonly IReadOnlyDictionary<string, string> ReadSummaries = new Dictionary<
        string,
        string
    >
    {
        ["capabilities"] = "Read reported energy and charging capabilities.",
        ["battery"] = "Read battery information from Energy state.",
        ["charging"] = "Read charging information from Energy state.",
        ["location"] = "Read the vehicle's private, last-known position.",
        ["odometer"] = "Read reported odometer distance.",
        ["doors"] = "Read door and central-lock states.",
        ["windows"] = "Read window and sunroof states.",
        ["tyres"] = "Read tyre warning states, not numerical pressures.",
        ["diagnostics"] = "Read workshop and service diagnostics.",
        ["engine-diagnostics"] = "Read engine oil and coolant warnings.",
        ["engine-status"] = "Read the reported engine running state.",
        ["fuel"] = "Read reported fuel amount.",
        ["brakes"] = "Read the brake-fluid-level warning.",
        ["warnings"] = "Read exterior lighting warning states.",
        ["statistics"] = "Read reported trip and consumption statistics.",
        ["commands"] = "Discover Volvo vehicle commands without executing them.",
        ["command-accessibility"] = "Read Volvo command availability without taking action.",
    };

    private static readonly IReadOnlyDictionary<string, string> Details = new Dictionary<
        string,
        string
    >
    {
        ["root"] =
            "Read-only Volvo CLI: no vehicle actions. Start with volvo auth login, then volvo vehicles. "
            + "volvo vehicle reads details; volvo vehicle select saves a local choice. Use volvo <command> --help for options and examples. "
            + "The commands command is Volvo command discovery, not CLI help. VIN and location output are private; do not share live output.",
        ["vehicles"] =
            "List vehicles authorized for the current account. Use volvo vehicle select <VIN> to save one for future reads; "
            + "listing vehicles does not select one. VINs are private data.",
        ["vehicle"] =
            "Without a subcommand, read vehicle details such as model and powertrain information where supplied. "
            + "The select subcommand saves an authorized vehicle locally, not a vehicle setting.",
        ["vehicle select"] =
            "Save a VIN for future reads. Requires membership in the current account's authorized vehicle list; "
            + "does not change anything in the vehicle. Login and logout clear the saved selection. Use volvo vehicles to find authorized VINs.",
        ["auth"] =
            "Manage the securely saved local app login: login obtains interactive consent, refresh renews once, "
            + "status reads local metadata, and logout removes local secrets. See volvo auth <command> --help and docs/authentication.md.",
        ["auth login"] =
            "Interactive Volvo consent using PKCE; securely persist credentials and returned tokens locally. "
            + "Requests the full owner-approved scope list, not a guarantee of granted permissions or vehicle support. Missing credentials use hidden inputs. "
            + "Default: start a localhost HTTPS callback listener and open a browser. --manual prints the authorization URL and accepts the complete callback "
            + "in a hidden prompt, without a listener or local certificate. --no-browser keeps the listener and prints the URL for a trusted browser/SSH tunnel. "
            + "--manual and --no-browser are mutually exclusive. Listener modes require a trusted localhost certificate before login; "
            + "see docs/authentication.md for certificate and tunnel setup. JSON/redirected login cannot perform initial consent. "
            + "Never share credentials or authorization/callback URLs. Next: volvo vehicles.",
        ["auth refresh"] =
            "Make one unattended refresh attempt using saved credentials, atomically persist rotating tokens, and output metadata only. "
            + "No browser or prompts; refresh does not expand consent. Ambiguous renewal requires a new login rather than blind replay. Next: volvo auth status.",
        ["auth status"] =
            "Read local authentication metadata, never credentials. This is not a live authentication check and does not refresh tokens. "
            + "Access-token expiry differs from provider-reported refresh-token expiry; unknown expiry is not unlimited. "
            + "No fixed refresh lifetime or extension on renewal is promised. Granted permissions may be unknown. Use volvo auth refresh to renew once.",
        ["auth logout"] =
            "Remove local credentials, tokens and saved vehicle selection; retry associated managed-key cleanup. "
            + "This is not remote Volvo revocation or secure erasure. External encryption keys and callback certificates are not deleted.",
        ["capabilities"] =
            "Reported Energy capabilities describe supported energy/charging data, not a guarantee of all vehicle features.",
        ["battery"] =
            "Both battery and charging read the same complete Energy state response; neither filters it or changes charging. "
            + "No implicit capabilities request is made. Fields can be missing or NOT_SUPPORTED.",
        ["charging"] =
            "Both charging and battery read the same complete Energy state response, not distinct endpoints or filtered views. "
            + "No charging settings are changed. Fields can be missing or NOT_SUPPORTED; human power in watts is shown as kW, JSON retains source units.",
        ["location"] =
            "Private last-known position, not live tracking; a measurement timestamp may be unavailable. "
            + "GeoJSON coordinates use longitude, latitude order, with optional altitude. Location is only included in status when explicitly requested.",
        ["odometer"] =
            "Reported distance retains provider units and source timestamps where supplied; it is not a live distance counter.",
        ["doors"] =
            "Reported door, hood, tailgate, tank-lid and central-lock states where supplied. Does not lock or unlock anything.",
        ["windows"] =
            "Reported window and sunroof states where supplied. Does not open or close anything.",
        ["tyres"] =
            "Reported per-wheel tyre warning states, not numerical tyre pressures or a full tyre inspection.",
        ["diagnostics"] =
            "Workshop diagnostics include service warning/trigger, time, distance or engine hours to service, and washer-fluid warning where supplied. "
            + "Use engine-diagnostics for oil/coolant warnings, or engine-status for running state.",
        ["engine-diagnostics"] =
            "Reported oil-level and engine-coolant-level warnings, not a complete engine diagnosis. "
            + "Workshop/service information is in diagnostics; running state is in engine-status.",
        ["engine-status"] =
            "Reported engine status, separate from oil/coolant engine-diagnostics and workshop diagnostics. Does not start or stop the engine.",
        ["fuel"] =
            "Reported fuel amount where supplied, retaining provider units and source timestamps; not a range estimate. See statistics for distance to empty.",
        ["brakes"] =
            "The supplied contract reports brakeFluidLevelWarning, not pad wear, braking performance or a complete brake inspection.",
        ["warnings"] =
            "Exterior lighting warnings where supplied, including brake, fog, position, beam, turn, registration-plate, hazard and reverse lights. "
            + "Not a complete list of all dashboard or safety warnings.",
        ["statistics"] =
            "Average speed, distance to empty, trip meters 1/2 and average fuel consumption where supplied. "
            + "Retains provider units/timestamps; does not reset trips or calculate live statistics.",
        ["commands"] =
            "Read Volvo's command-discovery endpoint, not CLI command help. Never execute returned actions or follow action links. "
            + "Discovery does not guarantee availability or permission. See command-accessibility; use volvo --help for CLI commands.",
        ["command-accessibility"] =
            "Read reported availability status and unavailable reason where supplied. "
            + "Availability is not a permission guarantee. Never execute actions or follow action links; see commands for discovery.",
        ["status"] =
            "Combine requested reads; default sections: energy,doors,odometer. --sections replaces the default list with comma-separated names, "
            + "trims whitespace and reads duplicates only once. Valid sections: vehicle, capabilities, energy, location, odometer, doors, windows, tyres, "
            + "diagnostics, engine-diagnostics, engine-status, fuel, brakes, warnings, statistics, commands, command-accessibility. "
            + "Use energy, not battery or charging, as a section name. Reads are sequential, non-atomic observations. "
            + "Failed sections retain partial results and return exit 1. Location remains opt-in: login consent alone never adds it to a report.",
    };

    public override IEnumerable<IRenderable> GetDescription(
        ICommandModel model,
        ICommandInfo? command
    )
    {
        foreach (var item in base.GetDescription(model, command))
            yield return item;
        var key = CommandPath(command);
        if (Details.TryGetValue(key, out var detail))
            yield return new Padder(new Text(detail), new Padding(4, 0, 0, 1));
        if (IsVehicleRead(key))
            yield return new Padder(new Text(Selection), new Padding(4, 0, 0, 1));
    }

    private static string CommandPath(ICommandInfo? command) =>
        command switch
        {
            null => "root",
            { Parent: null } => command.Name,
            _ => $"{CommandPath(command.Parent)} {command.Name}",
        };

    private static bool IsVehicleRead(string key) =>
        key is "vehicle" or "status" || ReadSummaries.ContainsKey(key);

    public override IEnumerable<IRenderable> GetOptions(ICommandModel model, ICommandInfo? command)
    {
        // Spectre's branch table omits settings on its default command.
        foreach (var item in base.GetOptions(model, command?.DefaultCommand ?? command))
            yield return item;
        yield return new Text("\nGLOBAL OPTIONS:\n");
        yield return new Padder(
            new Text(
                "--json  Write structured JSON without interactive prompts. May appear anywhere before --. Help/version use data.text."
            ),
            new Padding(4, 0, 0, 1)
        );
    }
}
