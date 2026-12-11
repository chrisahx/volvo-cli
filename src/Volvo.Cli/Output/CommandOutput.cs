using System.Text.Json;
using System.Text.Json.Serialization;
using Spectre.Console;
using Spectre.Console.Cli;
using Volvo.Cli.Auth;
using Volvo.Core;

namespace Volvo.Cli.Output;

internal sealed class ContractPendingException : Exception;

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

    internal int Data(object data)
    {
        Written = true;
        if (json)
            stdout.WriteLine(JsonSerializer.Serialize(new { data }, Options));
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
            console.Write(table);
        }
        else
            console.WriteLine(JsonSerializer.Serialize(data, Options));
        return 0;
    }

    internal int Failure(Exception ex)
    {
        var (exit, code, message) = ex switch
        {
            ContractPendingException => (
                1,
                "contract_verification_required",
                "Login and vehicle reads are blocked until the Volvo registration, callback, scopes and API contracts are owner-verified. See docs/volvo/contract-status.md. Do not send credentials through chat."
            ),
            LoginRequiredException login => (3, "login_required", login.Message),
            CommandParseException => (
                2,
                "invalid_arguments",
                "Invalid command or arguments. See volvo --help."
            ),
            OperationCanceledException => (1, "cancelled", "The operation was cancelled."),
            VolvoApiException api => (
                api.StatusCode
                    is System.Net.HttpStatusCode.Unauthorized
                        or System.Net.HttpStatusCode.Forbidden
                    ? 3
                    : 1,
                api.ErrorCode,
                api.Message
            ),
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
        return Failure(exit, code, message);
    }

    internal int Failure(int exit, string code, string message)
    {
        Written = true;
        if (json)
            stdout.WriteLine(
                JsonSerializer.Serialize(new { error = new { code, message } }, Options)
            );
        else
            stderr.WriteLine(message);
        return exit;
    }
}
