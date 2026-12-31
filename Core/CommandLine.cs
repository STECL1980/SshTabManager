using System.Text;

namespace SshTabManager;

public static class CommandLine
{
    /// <summary>Quotes one argument according to the MSVC runtime (CommandLineToArgvW) rules.</summary>
    public static string Quote(string value)
    {
        if (value.Length > 0 && value.IndexOfAny([' ', '\t', '\n', '\v', '"']) < 0) return value;

        var result = new StringBuilder("\"");
        var backslashes = 0;
        foreach (var ch in value)
        {
            if (ch == '\\') { backslashes++; continue; }
            // Backslashes are only special when they precede a quote.
            result.Append('\\', ch == '"' ? backslashes * 2 + 1 : backslashes).Append(ch);
            backslashes = 0;
        }
        return result.Append('\\', backslashes * 2).Append('"').ToString();
    }

    public static string Build(string executable, IEnumerable<string> arguments) =>
        string.Join(" ", arguments.Prepend(executable).Select(Quote));

    /// <summary>Splits the "extra options" field. Double quotes group words; backslashes stay literal.</summary>
    public static List<string> Split(string input)
    {
        var result = new List<string>();
        var current = new StringBuilder();
        bool quoted = false, hasToken = false;
        foreach (var ch in input)
        {
            if (ch == '"') { quoted = !quoted; hasToken = true; }
            else if (char.IsWhiteSpace(ch) && !quoted)
            {
                if (hasToken) result.Add(current.ToString());
                current.Clear();
                hasToken = false;
            }
            else { current.Append(ch); hasToken = true; }
        }
        if (quoted) throw new FormatException("Unterminated quote in extra OpenSSH options.");
        if (hasToken) result.Add(current.ToString());
        return result;
    }
}
