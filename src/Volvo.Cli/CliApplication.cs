using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using Volvo.Cli.Auth;
using Volvo.Cli.Commands;
using Volvo.Cli.Output;
using Volvo.Cli.Storage;

namespace Volvo.Cli;

internal static class CliApplication
{
    internal static async Task<int> RunAsync(
        string[] args,
        Func<string, string?> environment,
        TextWriter stdout,
        TextWriter stderr,
        CancellationToken ct,
        INativeTokenStore? nativeStore = null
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
                Interactive = InteractionSupport.No,
                Out = new AnsiConsoleOutput(json ? buffer : stdout),
            }
        );
        var output = new CommandOutput(json, stdout, stderr, console);
        try
        {
            var store = new LocalStore(LocalStore.DataDirectory(environment));
            var auth = new LocalAuth(
                store,
                TimeProvider.System,
                environment,
                (_, _) => throw new ContractPendingException(),
                nativeStore
            );
            var services = new ServiceCollection().AddSingleton(auth).AddSingleton(output);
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
            config.AddBranch("auth", auth =>
            {
                auth.AddCommand<Login>("login")
                    .WithDescription("Blocked pending owner verification of the Volvo contract.");
                auth.AddCommand<Commands.Status>("status")
                    .WithDescription("Show local authentication metadata, never credentials.");
                auth.AddCommand<Logout>("logout")
                    .WithDescription(
                        "Remove local secrets and retry managed-key cleanup; no remote revocation."
                    );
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
