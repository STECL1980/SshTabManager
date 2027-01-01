using System.IO;
using System.Text.Json;

namespace SshTabManager;

/// <summary>Everything in one JSON file.</summary>
public sealed class BackupData
{
    public const int CurrentVersion = 1;
    public int SshTabManagerBackup { get; set; }
    public List<string> Folders { get; set; } = new();
    public List<ConnectionItem> Connections { get; set; } = new();
    public List<ScriptItem> Scripts { get; set; } = new();
    public AppSettings? Settings { get; set; }
}

public enum RestoreMode { Cancel, Add, Replace }

public interface IBackupDialogs
{
    string? AskBackupSavePath();
    string? AskBackupOpenPath();
    RestoreMode AskRestoreMode(int connections, int scripts);
    void Warn(string message);
}

public sealed class BackupService(MainViewModel connections, ScriptsViewModel scripts, SettingsViewModel settings,
    IBackupDialogs dialogs, string safetyDirectory) : Observable
{
    private const long MaxFileSize = 10 * 1024 * 1024;
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };
    private Func<string> _status = () => "";

    public string Status => _status();
    public void Relocalize() => Raise(nameof(Status));
    private void SetStatus(Func<string> text) { _status = text; Raise(nameof(Status)); }

    public void Create()
    {
        if (dialogs.AskBackupSavePath() is not { } path) return;
        try
        {
            Write(path);
            SetStatus(() => Loc.T("BackupCreated", path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            dialogs.Warn(Loc.T("BackupFailed", ex.Message));
        }
    }

    public void Restore()
    {
        if (dialogs.AskBackupOpenPath() is not { } path) return;
        BackupData backup;
        try { backup = Read(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            dialogs.Warn(Loc.T("RestoreFailed", ex.Message));
            return;
        }

        var mode = dialogs.AskRestoreMode(backup.Connections.Count, backup.Scripts.Count);
        if (mode == RestoreMode.Cancel) return;
        var data = ConnectionStore.Normalize(new AppData { Connections = backup.Connections, Folders = backup.Folders });
        connections.ReviewExtraOptions(data);

        if (mode == RestoreMode.Add)
        {
            var (added, addedScripts) = (connections.AddFrom(data), scripts.AddFrom(backup.Scripts));
            SetStatus(() => Loc.T("Added", added, addedScripts));
            return;
        }

        // Nothing is replaced unless the current state has been saved.
        var safety = Path.Combine(safetyDirectory, $"before-restore-{DateTime.Now:yyyyMMdd-HHmmss-fff}.json");
        try
        {
            Directory.CreateDirectory(safetyDirectory);
            Write(safety);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            dialogs.Warn(Loc.T("BackupFailed", ex.Message));
            return;
        }

        var complete = connections.ReplaceWith(data);
        complete &= scripts.ReplaceWith(backup.Scripts);
        if (backup.Settings is { } restored) complete &= settings.Apply(restored);
        SetStatus(() => Loc.T(complete ? "Replaced" : "RestoreIncomplete", safety));
    }

    private void Write(string path)
    {
        var data = new BackupData
        {
            SshTabManagerBackup = BackupData.CurrentVersion,
            Folders = connections.Data.Folders,
            Connections = connections.Data.Connections,
            Scripts = scripts.Items.ToList(),
            Settings = settings.Snapshot
        };
        File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(data, Json));
        File.Move(path + ".tmp", path, overwrite: true);
    }

    public static BackupData Read(string path)
    {
        if (new FileInfo(path).Length > MaxFileSize) throw new InvalidDataException(Loc.T("FileTooLarge"));
        try
        {
            var data = JsonSerializer.Deserialize<BackupData>(File.ReadAllText(path), Json);
            if (data is not { SshTabManagerBackup: BackupData.CurrentVersion })
                throw new InvalidDataException(Loc.T("NotABackup"));
            data.Folders ??= [];
            data.Connections = (data.Connections ?? []).Where(c => c is not null).ToList();
            data.Scripts = (data.Scripts ?? []).Where(s => s is not null).ToList();
            return data;
        }
        catch (JsonException ex) { throw new InvalidDataException(ex.Message, ex); }
    }
}
