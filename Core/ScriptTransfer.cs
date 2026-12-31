using System.IO;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;

namespace SshTabManager;

/// <summary>Export and import of scripts. The format follows the file extension (.json or .xml).</summary>
public static class ScriptTransfer
{
    private const string RootName = "SshTabManagerScripts";
    private const long MaxFileSize = 5 * 1024 * 1024;
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };

    public static void Export(IEnumerable<ScriptItem> scripts, string path)
    {
        var temp = path + ".tmp";
        if (IsXml(path))
            new XDocument(new XElement(RootName, new XAttribute("version", 1),
                scripts.Select(s => new XElement("Script", new XAttribute("name", s.Name),
                    s.Confirm ? new XAttribute("confirm", true) : null, ScriptText.Clean(s.Text))))).Save(temp);
        else
            File.WriteAllText(temp, JsonSerializer.Serialize(new ScriptData { Scripts = scripts.ToList() }, Json));
        File.Move(temp, path, overwrite: true);
    }

    /// <summary>Reads a file. Throws InvalidDataException if it is not a script file.</summary>
    public static List<ScriptItem> Read(string path)
    {
        if (new FileInfo(path).Length > MaxFileSize) throw new InvalidDataException("The file is too large.");
        try { return IsXml(path) ? FromXml(path) : FromJson(File.ReadAllText(path)); }
        catch (Exception ex) when (ex is JsonException or XmlException)
        {
            throw new InvalidDataException(ex.Message, ex);
        }
    }

    /// <summary>
    /// Returns the entries to add. Existing scripts are never changed; a different script with a
    /// known name gets a number.
    /// </summary>
    public static (List<ScriptItem> Added, int Duplicates, int Invalid) Merge(
        IReadOnlyCollection<ScriptItem> existing, IEnumerable<ScriptItem> source)
    {
        var known = existing.ToList();
        var added = new List<ScriptItem>();
        int duplicates = 0, invalid = 0;
        foreach (var script in source)
        {
            var name = (script?.Name ?? "").Trim();
            var text = ScriptText.Clean(script?.Text);
            if (name.Length == 0 || string.IsNullOrWhiteSpace(text)) { invalid++; continue; }
            if (known.Any(k => ScriptText.Clean(k.Text) == text && (k.Name == name || k.Name.StartsWith(name + " (", StringComparison.Ordinal))))
            {
                duplicates++;
                continue;
            }
            var unique = name;
            for (var i = 2; known.Any(k => k.Name == unique); i++) unique = $"{name} ({i})";
            var item = new ScriptItem { Name = unique, Text = text, Confirm = script!.Confirm };
            known.Add(item);
            added.Add(item);
        }
        return (added, duplicates, invalid);
    }

    private static bool IsXml(string path) => Path.GetExtension(path).Equals(".xml", StringComparison.OrdinalIgnoreCase);

    private static List<ScriptItem> FromJson(string json)
    {
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Object ||
            !document.RootElement.EnumerateObject().Any(p => p.Name.Equals("Scripts", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("The file contains no script list.");
        return document.RootElement.Deserialize<ScriptData>(Json)!.Scripts ?? [];
    }

    private static List<ScriptItem> FromXml(string path)
    {
        using var reader = XmlReader.Create(path, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        var root = XDocument.Load(reader).Root;
        if (root?.Name.LocalName != RootName) throw new InvalidDataException("This is not a script export.");
        return root.Elements("Script")
            .Select(x => new ScriptItem { Name = (string?)x.Attribute("name") ?? "", Text = x.Value,
                Confirm = string.Equals((string?)x.Attribute("confirm"), "true", StringComparison.OrdinalIgnoreCase)
            }).ToList();
    }
}
