using System.IO;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;

namespace SshTabManager;

public sealed record MergeResult(int Added, int Duplicates, int Invalid);

/// <summary>Export and import of connections. The format follows the file extension (.json or .xml).</summary>
public static class ConnectionTransfer
{
    private const string RootName = "SshTabManager";
    private const string FormerRootName = "KeyguardSshManager"; // exports of versions up to 0.15
    private const long MaxFileSize = 5 * 1024 * 1024;
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };

    public static void Export(AppData data, string path)
    {
        var temp = path + ".tmp";
        if (IsXml(path)) ToXml(data).Save(temp);
        else File.WriteAllText(temp, JsonSerializer.Serialize(data, Json));
        File.Move(temp, path, overwrite: true);
    }

    /// <summary>Reads a file. Throws InvalidDataException if it is not a connection file.</summary>
    public static AppData Read(string path)
    {
        if (new FileInfo(path).Length > MaxFileSize) throw new InvalidDataException("The file is too large.");
        try
        {
            return ConnectionStore.Normalize(IsXml(path) ? FromXml(path) : FromJson(File.ReadAllText(path)));
        }
        catch (Exception ex) when (ex is JsonException or XmlException)
        {
            throw new InvalidDataException(ex.Message, ex);
        }
    }

    /// <summary>Adds new entries to the target. Existing entries are never changed or removed.</summary>
    public static MergeResult Merge(AppData target, AppData source)
    {
        int added = 0, duplicates = 0, invalid = 0;
        var known = target.Connections.Select(Key).ToHashSet();
        target.Folders.AddRange(source.Folders);
        foreach (var connection in source.Connections)
        {
            if (SshCommandBuilder.Validate(connection) is not null) invalid++;
            else if (!known.Add(Key(connection))) duplicates++;
            else { target.Connections.Add(connection); added++; }
        }
        ConnectionStore.Normalize(target);
        return new(added, duplicates, invalid);
    }

    private static object Key(ConnectionItem c) => (c.Name, c.Host, c.Port, c.User, c.Folder.ToUpperInvariant(),
        c.UseKeyguardAgent, c.IdentityAgent ?? "", c.ExtraOptions ?? "");

    private static bool IsXml(string path) => Path.GetExtension(path).Equals(".xml", StringComparison.OrdinalIgnoreCase);

    private static AppData FromJson(string json)
    {
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Object ||
            !document.RootElement.EnumerateObject().Any(p => p.Name.Equals("Connections", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("The file contains no connection list.");
        return document.RootElement.Deserialize<AppData>(Json)!;
    }

    private static XDocument ToXml(AppData data) => new(
        new XElement(RootName, new XAttribute("version", 1),
            new XElement("Folders", data.Folders.Select(f => new XElement("Folder", f))),
            new XElement("Connections", data.Connections.Select(c => new XElement("Connection",
                new XAttribute("name", c.Name),
                new XAttribute("host", c.Host),
                new XAttribute("port", c.Port),
                new XAttribute("user", c.User),
                new XAttribute("folder", c.Folder),
                new XAttribute("useKeyguardAgent", c.UseKeyguardAgent),
                c.IdentityAgent is null ? null : new XElement("IdentityAgent", c.IdentityAgent),
                c.ExtraOptions is null ? null : new XElement("ExtraOptions", c.ExtraOptions))))));

    private static AppData FromXml(string path)
    {
        using var reader = XmlReader.Create(path, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        var root = XDocument.Load(reader).Root;
        if (root?.Name.LocalName is not (RootName or FormerRootName)) throw new InvalidDataException("This is not a SSH TabManager export.");
        return new AppData
        {
            Folders = root.Elements("Folders").Elements("Folder").Select(f => f.Value).ToList(),
            Connections = root.Elements("Connections").Elements("Connection").Select(x => new ConnectionItem
            {
                Name = (string?)x.Attribute("name") ?? "",
                Host = (string?)x.Attribute("host") ?? "",
                User = (string?)x.Attribute("user") ?? "",
                Folder = (string?)x.Attribute("folder") ?? "",
                Port = x.Attribute("port") is not { } port ? 22 : int.TryParse(port.Value, out var p) ? p : 0,
                UseKeyguardAgent = !string.Equals((string?)x.Attribute("useKeyguardAgent"), "false", StringComparison.OrdinalIgnoreCase),
                IdentityAgent = (string?)x.Element("IdentityAgent"),
                ExtraOptions = (string?)x.Element("ExtraOptions")
            }).ToList()
        };
    }
}
