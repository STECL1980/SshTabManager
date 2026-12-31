using System.IO;

namespace SshTabManager;

public static class SshLocator
{
    /// <summary>
    /// Prefers the Windows OpenSSH client (it can open named pipes; the one shipped with Git cannot).
    /// Relative PATH entries are ignored so that no ssh.exe from the working directory gets started.
    /// </summary>
    public static string? Find(string systemDirectory, string? pathVariable, Func<string, bool> exists, string name = "ssh.exe")
    {
        var system = Path.Combine(systemDirectory, "OpenSSH", name);
        if (exists(system)) return system;

        return (pathVariable ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(dir => dir.Trim().Trim('"'))
            .Where(Path.IsPathFullyQualified)
            .Select(dir => Path.Combine(dir, name))
            .FirstOrDefault(exists);
    }
}
