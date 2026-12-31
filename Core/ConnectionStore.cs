using System.IO;
using System.Text.Json;

namespace SshTabManager;

public sealed class ConnectionStore(string dataFile)
{
    public const string DefaultFolder = "Servers";
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    private bool _canSave = true;

    /// <summary>Loads the data. A damaged file is copied aside before anything can overwrite it.</summary>
    public (AppData Data, string? Warning) Load()
    {
        _canSave = true;
        if (!File.Exists(dataFile)) return (Normalize(new AppData()), null);

        string json;
        try { json = File.ReadAllText(dataFile); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _canSave = false;
            return (Normalize(new AppData()), $"Could not read the configuration. Saving is disabled.\n{ex.Message}");
        }

        try
        {
            var data = JsonSerializer.Deserialize<AppData>(json) ?? throw new JsonException("The file contains no data.");
            return (Normalize(data), null);
        }
        catch (JsonException ex)
        {
            var backup = Path.ChangeExtension(dataFile, $".corrupt-{DateTime.Now:yyyyMMdd-HHmmss-fff}.json");
            try { File.Copy(dataFile, backup); }
            catch (Exception copy) when (copy is IOException or UnauthorizedAccessException)
            {
                _canSave = false;
                return (Normalize(new AppData()), $"The configuration is damaged and could not be backed up. Saving is disabled.\n{copy.Message}");
            }
            return (Normalize(new AppData()), $"The configuration is damaged. A copy was saved as:\n{backup}\n\n{ex.Message}");
        }
    }

    /// <summary>Writes to a temporary file first; the previous version is kept as *.bak.</summary>
    public void Save(AppData data)
    {
        if (!_canSave) throw new IOException("Saving is disabled because the existing configuration could not be read.");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(dataFile))!);
        var temp = dataFile + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(data, Options));
        if (File.Exists(dataFile)) File.Replace(temp, dataFile, dataFile + ".bak");
        else File.Move(temp, dataFile);
    }

    /// <summary>Repairs nulls and makes folder names unique regardless of upper/lower case.</summary>
    public static AppData Normalize(AppData data)
    {
        var connections = (data.Connections ?? []).Where(c => c is not null).ToList();
        var folders = new List<string> { DefaultFolder };
        // Adds every level of the path and returns it in the spelling that was seen first.
        string Canonical(string? path)
        {
            var clean = FolderTree.Clean(path);
            var result = "";
            foreach (var segment in (clean.Length == 0 ? DefaultFolder : clean).Split(FolderTree.Separator))
            {
                var candidate = FolderTree.Combine(result, segment);
                var existing = folders.FirstOrDefault(f => FolderTree.Same(f, candidate));
                if (existing is null) folders.Add(candidate);
                result = existing ?? candidate;
            }
            return result;
        }
        foreach (var folder in data.Folders ?? []) Canonical(folder);
        foreach (var c in connections)
        {
            c.Name ??= ""; c.Host ??= ""; c.User ??= "";
            c.Folder = Canonical(c.Folder);
        }
        data.Connections = connections;
        data.Folders = folders;
        return data;
    }
}
