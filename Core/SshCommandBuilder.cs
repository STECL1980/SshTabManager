namespace SshTabManager;

public static class SshCommandBuilder
{
    // Forward slashes: OpenSSH treats "\\" in option values as an escape sequence.
    public const string DefaultAgentPipe = "//./pipe/keyguard-ssh-agent";

    public static List<string> BuildArguments(ConnectionItem c)
    {
        if (Validate(c) is { } error) throw new ArgumentException(error);

        var args = new List<string> { "-p", c.Port.ToString() };
        if (c.UseKeyguardAgent)
        {
            var pipe = string.IsNullOrWhiteSpace(c.IdentityAgent) ? DefaultAgentPipe : c.IdentityAgent.Trim();
            pipe = pipe.Trim('"').Replace('\\', '/');
            if (pipe.Contains(' ')) pipe = $"\"{pipe}\"";
            args.AddRange(["-o", "IdentityAgent=" + pipe, "-o", "IdentitiesOnly=no"]);
        }
        if (!string.IsNullOrWhiteSpace(c.ExtraOptions))
            args.AddRange(CommandLine.Split(c.ExtraOptions));
        args.Add("--"); // the destination can never be read as an option
        args.Add($"{c.User}@{c.Host}");
        return args;
    }

    /// <summary>Returns null if the connection is usable, otherwise a message for the user.</summary>
    public static string? Validate(ConnectionItem c)
    {
        if (string.IsNullOrWhiteSpace(c.Name)) return "Please enter a display name.";
        if (!IsSafeTarget(c.Host) || c.Host.Contains('@')) return "Please enter a valid host (no spaces, no leading '-').";
        if (!IsSafeTarget(c.User)) return "Please enter a valid username (no spaces, no leading '-').";
        if (c.Port is < 1 or > 65535) return "The port must be between 1 and 65535.";
        try { CommandLine.Split(c.ExtraOptions ?? ""); }
        catch (FormatException ex) { return ex.Message; }
        return null;
    }

    private static bool IsSafeTarget(string value) =>
        !string.IsNullOrWhiteSpace(value) && value[0] != '-' &&
        !value.Any(ch => char.IsWhiteSpace(ch) || char.IsControl(ch));
}
