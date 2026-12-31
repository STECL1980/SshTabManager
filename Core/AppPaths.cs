using System.IO;

namespace SshTabManager;

/// <summary>Portable layout: all data lives in "data" next to the executable.</summary>
public sealed record AppPaths(string DataDirectory, string? Warning)
{
    public string ConnectionsFile => Path.Combine(DataDirectory, "connections.json");
    public string ScriptsFile => Path.Combine(DataDirectory, "scripts.json");
    public string BrowserDirectory => Path.Combine(DataDirectory, "WebView2");

    public static AppPaths Resolve(string exeDirectory, string localAppData)
    {
        var portable = new AppPaths(Path.Combine(exeDirectory, "data"), null);
        // Existing portable data always wins, even on a write protected medium.
        if (File.Exists(portable.ConnectionsFile)) return portable;

        var installed = new AppPaths(Path.Combine(localAppData, "SshTabManager"), null);
        // The application was called KeyguardSshManager up to version 0.15.
        var former = Path.Combine(localAppData, "KeyguardSshManager", "connections.json");
        var previous = File.Exists(installed.ConnectionsFile) ? installed.ConnectionsFile : former;
        try
        {
            Directory.CreateDirectory(portable.DataDirectory);
            using (File.Create(Path.Combine(portable.DataDirectory, Path.GetRandomFileName()), 1, FileOptions.DeleteOnClose)) { }
            // Take over the connections of earlier versions once. The original stays untouched.
            if (File.Exists(previous)) File.Copy(previous, portable.ConnectionsFile);
            return portable;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            var warning = $"The program folder cannot be used for data. Using instead:\n{installed.DataDirectory}\n\n{ex.Message}";
            if (previous == former && File.Exists(former))
            {
                try
                {
                    Directory.CreateDirectory(installed.DataDirectory);
                    File.Copy(former, installed.ConnectionsFile);
                }
                catch (Exception copy) when (copy is IOException or UnauthorizedAccessException)
                {
                    warning += $"\n\nConnections of the previous version could not be copied from:\n{former}\n{copy.Message}";
                }
            }
            return installed with { Warning = warning };
        }
    }
}
