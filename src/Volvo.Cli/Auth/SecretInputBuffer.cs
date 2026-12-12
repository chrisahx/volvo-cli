using System.Text;

namespace Volvo.Cli.Auth;

// Keystroke editing is separate from terminal I/O so no-echo behavior can be tested without a real TTY.
internal sealed class SecretInputBuffer : IDisposable
{
    private readonly StringBuilder _value = new();
    internal string Value => _value.ToString();

    internal bool Push(ConsoleKeyInfo key)
    {
        switch (key.Key)
        {
            case ConsoleKey.Enter:
                return true;
            case ConsoleKey.Escape:
                throw new OperationCanceledException();
            case ConsoleKey.Backspace:
                if (_value.Length > 0)
                    _value.Length--;
                return false;
            default:
                Append(key.KeyChar);
                return false;
        }
    }

    private void Append(char value)
    {
        if (char.IsControl(value))
            return;
        if (_value.Length >= 16384)
            throw new AuthFlowException(
                "input_too_long",
                "Terminal input exceeds the supported size."
            );
        _value.Append(value);
    }

    public void Dispose() => _value.Clear(); // Managed strings are not guaranteed secure erasure.
}
