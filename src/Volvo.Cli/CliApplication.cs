using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using Volvo.Cli.Auth;
using Volvo.Cli.Commands;
using Volvo.Cli.Output;
using Volvo.Cli.Storage;
using Volvo.Core;

namespace Volvo.Cli;

internal static class CliApplication
{
    internal static async Task<int> RunAsync(
        string[] args,
        Func<string, string?> environment,
        TextWriter stdout,
        TextWriter stderr,
        CancellationToken ct,
        INativeTokenStore? nativeStore = null,
        AuthRuntime? runtime = null
    )
    {
        var end = Array.IndexOf(args, "--");
        if (end < 0)
            end = args.Length;
        var json = args.Take(end).Contains("--json", StringComparer.Ordinal);
        var commandArgs = args.Where((arg, index) => arg != "--json" || index >= end).ToArray();
        using var buffer = new StringWriter();
        var console = AnsiConsole.Create(
            new AnsiConsoleSettings
            {
                Ansi = json ? AnsiSupport.No : AnsiSupport.Detect,
                Interactive = json ? InteractionSupport.No : InteractionSupport.Detect,
                // CI enrichers can override AnsiSupport.No (for example on GitHub Actions).
                // Machine-readable help must never inherit terminal styling.
                Enrichment = new ProfileEnrichment { UseDefaultEnrichers = !json },
                Out = new AnsiConsoleOutput(json ? buffer : stdout),
            }
        );
        var output = new CommandOutput(json, stdout, stderr, console);
        try
        {
            var store = new LocalStore(LocalStore.DataDirectory(environment));
            using var ownedHttp = runtime is null ? CreateHttpClient() : null;
            var interaction = runtime?.Interaction ?? new TerminalLoginInteraction(stderr);
            var protocol = new VolvoAuthClient(runtime?.Http ?? ownedHttp!, runtime?.Clock);
            var oauth = new VolvoOAuthSession(protocol);
            var auth = new LocalAuth(
                store,
                runtime?.Clock ?? TimeProvider.System,
                environment,
                oauth.RefreshAsync,
                nativeStore
            );
            var flow = new LoginFlow(
                protocol,
                oauth,
                auth,
                environment,
                interaction,
                runtime?.CallbackHost ?? new HttpsCallbackHost(environment, interaction),
                !json,
                runtime?.LoginTimeout ?? TimeSpan.FromMinutes(5),
                runtime?.Clock ?? TimeProvider.System
            );
            var services = new ServiceCollection()
                .AddSingleton(auth)
                .AddSingleton(output)
                .AddSingleton(flow)
                .AddSingleton(
                    new TelemetrySession(
                        auth,
                        new VehicleSelection(store),
                        runtime?.Http ?? ownedHttp!,
                        !json && interaction.IsInteractive
                            ? (choices, cancellation) =>
                                console.PromptAsync(
                                    new SelectionPrompt<string>()
                                        .Title("Select a vehicle for this read")
                                        .AddChoices(choices),
                                    cancellation
                                )
                            : null
                    )
                );
            var app = new CommandApp(new Registrar(services));
            Configure(app, console);
            var result = await app.RunAsync(commandArgs, ct);
            if (result != 0 && !output.Written)
                return output.Failure(
                    2,
                    "invalid_arguments",
                    "Invalid command or arguments. See volvo --help."
                );
            return json && !output.Written ? output.Data(new { text = buffer.ToString() }) : result;
        }
        catch (Exception ex)
        {
            return output.Failure(ex);
        }
    }

    private static HttpClient CreateHttpClient() =>
        new(new SocketsHttpHandler { AllowAutoRedirect = false })
        {
            Timeout = TimeSpan.FromSeconds(30),
        };

    private static void Configure(CommandApp app, IAnsiConsole console)
    {
        app.Configure(config =>
        {
            config.SetApplicationName("volvo");
            config.SetApplicationVersion(
                typeof(CliApplication)
                    .Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!
                    .InformationalVersion.Split('+')[0]
            );
            config.ConfigureConsole(console);
            config.PropagateExceptions();
            config.UseStrictParsing();
            config.SetHelpProvider(new CommandHelp(config.Settings));
            config.AddExample(["auth", "login"]);
            config.AddExample(["vehicles", "--json"]);
            config.AddExample(["location", "--help"]);
            config
                .AddCommand<VehiclesCommand>("vehicles")
                .WithDescription("List authorized vehicles.")
                .WithExample(["vehicles", "--json"]);
            config.AddBranch("vehicle", vehicle =>
            {
                vehicle.SetDescription("Read vehicle details or save a local VIN selection.");
                vehicle.AddExample(["vehicle"]);
                vehicle.AddExample(["vehicle", "--vin", "YV1TEST1234567890", "--json"]);
                vehicle.AddExample(["vehicle", "select", "YV1TEST1234567890"]);
                vehicle.SetDefaultCommand<VehicleCommand>();
                vehicle
                    .AddCommand<SelectVehicle>("select")
                    .WithDescription("Save an authorized VIN for future reads; no vehicle change.")
                    .WithExample(["vehicle", "select", "YV1TEST1234567890"]);
            });
            foreach (var (name, summary) in CommandHelp.ReadSummaries)
                config
                    .AddCommand<ReadCommand>(name)
                    .WithDescription(summary)
                    .WithExample([name])
                    .WithExample([name, "--vin", "YV1TEST1234567890", "--json"]);
            config
                .AddCommand<StatusCommand>("status")
                .WithDescription("Combine selected vehicle reads into a partial-capable report.")
                .WithExample(["status"])
                .WithExample(["status", "--sections", "energy,location", "--json"]);
            config.AddBranch("auth", auth =>
            {
                auth.SetDescription("Manage local authorization, renewal and login metadata.");
                auth.AddExample(["auth", "login"]);
                auth.AddExample(["auth", "status", "--json"]);
                auth.AddCommand<Login>("login")
                    .WithDescription("Obtain interactive consent and securely save this app login.")
                    .WithExample(["auth", "login"])
                    .WithExample(["auth", "login", "--manual"])
                    .WithExample(["auth", "login", "--no-browser"]);
                auth.AddCommand<Refresh>("refresh")
                    .WithDescription(
                        "Refresh saved tokens once; output metadata only. No browser or prompts."
                    )
                    .WithExample(["auth", "refresh", "--json"]);
                auth.AddCommand<Commands.Status>("status")
                    .WithDescription("Show local authentication metadata, never credentials.")
                    .WithExample(["auth", "status", "--json"]);
                auth.AddCommand<Logout>("logout")
                    .WithDescription(
                        "Remove local secrets and retry managed-key cleanup; no remote revocation."
                    )
                    .WithExample(["auth", "logout", "--json"]);
            });
        });
    }

    private sealed class Registrar(IServiceCollection services) : ITypeRegistrar
    {
        public void Register(Type service, Type implementation) =>
            services.AddTransient(service, implementation);

        public void RegisterInstance(Type service, object implementation) =>
            services.AddSingleton(service, implementation);

        public void RegisterLazy(Type service, Func<object> factory) =>
            services.AddSingleton(service, _ => factory());

        public ITypeResolver Build() => new Resolver(services.BuildServiceProvider());
    }

    private sealed class Resolver(ServiceProvider provider) : ITypeResolver, IDisposable
    {
        public object? Resolve(Type? type) => type is null ? null : provider.GetService(type);

        public void Dispose() => provider.Dispose();
    }
}
