using System.Text.Json;
using System.Text.Json.Serialization;
using Spectre.Console;
using Spectre.Console.Cli;
using Volvo.Cli.Auth;
using Volvo.Cli.Commands;
using Volvo.Core;

namespace Volvo.Cli.Output;

internal sealed record CommandError(
    string Code,
    string Message,
    string? RequestId = null,
    double? RetryAfterSeconds = null
);

internal sealed class CommandOutput(
    bool json,
    TextWriter stdout,
    TextWriter stderr,
    IAnsiConsole console
)
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };
    internal bool Written { get; private set; }

    internal int Data(object data, int exit = 0)
    {
        Written = true;
        if (json)
            stdout.WriteLine(JsonSerializer.Serialize(new { data }, Options));
        else if (data is VehicleReport report)
            ResourceTable.Write(console, report);
        else if (data is AuthStatus status)
        {
            var table = new Table().AddColumn("Authentication").AddColumn("Value");
            table.AddRow("State", Markup.Escape(status.State));
            table.AddRow("Key provider", Markup.Escape(status.KeyProvider ?? "none"));
            table.AddRow(
                "Access expiry",
                Markup.Escape(status.AccessExpiresAt?.ToString("O") ?? "unknown")
            );
            table.AddRow(
                "Granted scopes",
                Markup.Escape(string.Join(" ", status.Scopes ?? Array.Empty<string>()))
            );
            table.AddRow(
                "Refresh expiry",
                Markup.Escape(status.RefreshExpiresAt?.ToString("O") ?? "unknown")
            );
            console.Write(table);
            foreach (var warning in status.Warnings ?? Array.Empty<AuthWarning>())
                stderr.WriteLine(warning.Code + ": " + warning.Message);
        }
        else
            console.WriteLine(JsonSerializer.Serialize(data, Options));
        return exit;
    }

    internal int Failure(Exception ex)
    {
        var (exit, code, message) = ex switch
        {
            AuthFlowException flow => (flow.ExitCode, flow.Code, flow.Message),
            LoginRequiredException login => (3, "login_required", login.Message),
            CommandParseException => (
                2,
                "invalid_arguments",
                "Invalid command or arguments. See volvo --help."
            ),
            OperationCanceledException => (1, "cancelled", "The operation was cancelled."),
            VolvoApiException api => ApiFailure(api),
            IOException or UnauthorizedAccessException => (
                1,
                "storage_unavailable",
                "Private local storage is unavailable or unsafe. Check ownership, permissions and linked paths."
            ),
            _ => (
                1,
                "operation_failed",
                "The operation failed. No credentials or provider response bodies are included in diagnostics."
            ),
        };
        var apiError = ex as VolvoApiException;
        return WriteFailure(
            exit,
            new CommandError(code, message, apiError?.RequestId, apiError?.RetryAfter?.TotalSeconds)
        );
    }

    private static (int Exit, string Code, string Message) ApiFailure(VolvoApiException api) =>
        (
            api.StatusCode
                is System.Net.HttpStatusCode.Unauthorized
                    or System.Net.HttpStatusCode.Forbidden
            || api.ErrorCode
                is "invalid_grant"
                    or "invalid_client"
                    or "access_denied"
                    or "invalid_scope"
                    or "consent_denied"
                ? 3
                : 1,
            api.ErrorCode,
            api.ErrorCode == "invalid_grant"
                ? "Volvo rejected the grant. Run volvo auth login again; refresh was not replayed."
                : api.Message
        );

    internal int Failure(int exit, string code, string message) =>
        WriteFailure(exit, new CommandError(code, message));

    private int WriteFailure(int exit, CommandError error)
    {
        Written = true;
        if (json)
            stdout.WriteLine(JsonSerializer.Serialize(new { error }, Options));
        else
            stderr.WriteLine(error.Message);
        return exit;
    }
}
