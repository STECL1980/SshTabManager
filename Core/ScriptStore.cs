using System.IO;
using System.Text.Json;

namespace SshTabManager;

public sealed class ScriptItem
{
    private const int PreviewLines = 30, PreviewWidth = 160;

    public string Name { get; set; } = "";
    public string Text { get; set; } = "";
    /// <summary>Show what will run and where, and ask, before this script is sent.</summary>
    public bool Confirm { get; set; }

    /// <summary>The first line that contains something, for the list.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string FirstLine => Lines().Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0) ?? "";

    /// <summary>The script for the tooltip, shortened so that it fits on the screen.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string Preview
    {
        get
        {
            var lines = Lines();
            var shown = lines.Take(PreviewLines).Select(l => l.Length > PreviewWidth ? l[..PreviewWidth] + "…" : l);
            var rest = lines.Length - PreviewLines;
            return string.Join("\n", shown) + (rest > 0 ? $"\n… {rest} more line(s)" : "");
        }
    }

    public override string ToString() => Name; // used by screen readers

    public bool Matches(string search) =>
        Name.Contains(search.Trim(), StringComparison.CurrentCultureIgnoreCase) ||
        Text.Contains(search.Trim(), StringComparison.CurrentCultureIgnoreCase);

    public ScriptItem Clone() => (ScriptItem)MemberwiseClone();

    private string[] Lines() => ScriptText.Clean(Text).Split('\n');
}

public static class ScriptText
{
    /// <summary>
    /// Uses "\n" line breaks, removes control characters other than tab and the line breaks at the end.
    /// </summary>
    public static string Clean(string? text) =>
        new string((text ?? "").Replace("\r\n", "\n").Replace('\r', '\n')
            .Where(c => c is '\n' or '\t' || !char.IsControl(c)).ToArray()).TrimEnd('\n');
}

public sealed class ScriptData
{
    public List<ScriptItem> Scripts { get; set; } = new();
}

public sealed class ScriptStore(string dataFile)
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    private bool _canSave = true;

    /// <summary>Loads the scripts. A damaged file is copied aside before anything can overwrite it.</summary>
    public (List<ScriptItem> Scripts, string? Warning) Load()
    {
        _canSave = true;
        if (!File.Exists(dataFile)) return (new(), null);

        string json;
        try { json = File.ReadAllText(dataFile); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _canSave = false;
            return (new(), $"Could not read the scripts. Saving them is disabled.\n{ex.Message}");
        }

        try
        {
            var data = JsonSerializer.Deserialize<ScriptData>(json) ?? throw new JsonException("The file contains no data.");
            var scripts = (data.Scripts ?? []).Where(s => s is not null).ToList();
            foreach (var s in scripts) { s.Name ??= ""; s.Text ??= ""; }
            return (scripts, null);
        }
        catch (JsonException ex)
        {
            var backup = Path.ChangeExtension(dataFile, $".corrupt-{DateTime.Now:yyyyMMdd-HHmmss-fff}.json");
            try { File.Copy(dataFile, backup); }
            catch (Exception copy) when (copy is IOException or UnauthorizedAccessException)
            {
                _canSave = false;
                return (new(), $"The scripts file is damaged and could not be backed up. Saving is disabled.\n{copy.Message}");
            }
            return (new(), $"The scripts file is damaged. A copy was saved as:\n{backup}\n\n{ex.Message}");
        }
    }

    /// <summary>Writes to a temporary file first; the previous version is kept as *.bak.</summary>
    public void Save(IEnumerable<ScriptItem> scripts)
    {
        if (!_canSave) throw new IOException("Saving is disabled because the existing scripts file could not be read.");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(dataFile))!);
        var temp = dataFile + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(new ScriptData { Scripts = scripts.ToList() }, Options));
        if (File.Exists(dataFile)) File.Replace(temp, dataFile, dataFile + ".bak");
        else File.Move(temp, dataFile);
    }
}
