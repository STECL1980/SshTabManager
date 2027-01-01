using System.IO;

namespace SshTabManager;

/// <summary>Portable layout: all data lives in "data" next to the executable.</summary>
public sealed record AppPaths(string DataDirectory, Func<string>? WarningText)
{
    /// <summary>Built when it is shown, so that it uses the language from the settings.</summary>
    public string? Warning => WarningText?.Invoke();
    public string SettingsFile => Path.Combine(DataDirectory, "settings.json");
    public string BackupDirectory => Path.Combine(DataDirectory, "backups");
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
            var reason = ex.Message;
            Func<string> warning = () => Loc.T("ProgramFolderUnusable", installed.DataDirectory, reason);
            if (previous == former && File.Exists(former))
            {
                try
                {
                    Directory.CreateDirectory(installed.DataDirectory);
                    File.Copy(former, installed.ConnectionsFile);
                }
                catch (Exception copy) when (copy is IOException or UnauthorizedAccessException)
                {
                    var (first, detail) = (warning, copy.Message);
                    warning = () => first() + "\n\n" + Loc.T("FormerNotCopied", former, detail);
                }
            }
            return installed with { WarningText = warning };
        }
    }
}
