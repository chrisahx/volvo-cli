using Volvo.Cli.Auth;

namespace Volvo.Tests.Cli;

public sealed class SecretInputTests
{
    [Fact]
    public void Input_edits_secret_without_echo_or_generated_secret_to_string()
    {
        using var buffer = new SecretInputBuffer();
        Assert.False(buffer.Push(Key('\b', ConsoleKey.Backspace)));
        Assert.False(buffer.Push(Key('s', ConsoleKey.S)));
        Assert.False(buffer.Push(Key('x', ConsoleKey.X)));
        Assert.False(buffer.Push(Key('\b', ConsoleKey.Backspace)));
        Assert.False(buffer.Push(Key('e', ConsoleKey.E)));
        Assert.False(buffer.Push(Key('\t', ConsoleKey.Tab)));
        Assert.True(buffer.Push(Key('\r', ConsoleKey.Enter)));
        Assert.Equal("se", buffer.Value);
        Assert.DoesNotContain("se", buffer.ToString(), StringComparison.Ordinal);
        buffer.Dispose();
        Assert.Equal("", buffer.Value);
    }

    [Fact]
    public void Escape_cancels_and_overlong_secret_fails()
    {
        using var buffer = new SecretInputBuffer();
        Assert.Throws<OperationCanceledException>(() =>
            buffer.Push(Key('\u001b', ConsoleKey.Escape))
        );
        for (var i = 0; i < 16384; i++)
            buffer.Push(Key('x', ConsoleKey.X));
        var error = Assert.Throws<AuthFlowException>(() => buffer.Push(Key('x', ConsoleKey.X)));
        Assert.Equal("input_too_long", error.Code);
    }

    private static ConsoleKeyInfo Key(char value, ConsoleKey key) =>
        new(value, key, false, false, false);
}
