using System.Text.RegularExpressions;

namespace SshTabManager;

/// <summary>
/// {{host}}, {{user}}, {{port}} and {{name}} come from the connection of the session, {{?Label}} is asked
/// before the run. Anything else in braces stays as it is (docker --format, Jinja, Go templates).
/// </summary>
public static partial class ScriptPlaceholders
{
    // Would be interpreted by the shell if an (imported) connection contained them.
    private const string Unsafe = ";&|<>$`'\"(){}*?!#";

    [GeneratedRegex(@"\{\{(?:(?<field>host|user|port|name)|\?(?<ask>[^{}\r\n]{1,60}))\}\}")]
    private static partial Regex Pattern();

    /// <summary>The labels to ask for, each once, in the order of their first use.</summary>
    public static List<string> Questions(string script) =>
        Pattern().Matches(script).Where(m => m.Groups["ask"].Success)
            .Select(m => m.Groups["ask"].Value.Trim()).Distinct().ToList();

    /// <summary>Replaces in one pass, so that braces inside a value are never replaced again.</summary>
    /// <exception cref="ArgumentException">A connection value must not be put into a shell command.</exception>
    public static string Expand(string script, ConnectionItem connection, IReadOnlyDictionary<string, string> answers) =>
        Pattern().Replace(script, match =>
        {
            if (match.Groups["ask"].Success) return answers[match.Groups["ask"].Value.Trim()];
            var field = match.Groups["field"].Value;
            var value = field switch
            {
                "host" => connection.Host,
                "user" => connection.User,
                "port" => connection.Port.ToString(),
                _ => connection.Name
            };
            if (value.Any(c => char.IsControl(c) || Unsafe.Contains(c)))
                throw new ArgumentException($"The {field} of '{connection.Name}' contains characters that the shell would interpret. Nothing was sent.");
            return value;
        });
}
