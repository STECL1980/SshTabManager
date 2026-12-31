using System.Text.Json.Serialization;

namespace SshTabManager;

public sealed class ConnectionItem
{
    public string Name { get; set; } = "New connection";
    public string Host { get; set; } = "";
    public int Port { get; set; } = 22;
    public string User { get; set; } = "";
    public string Folder { get; set; } = "Servers";
    public string? IdentityAgent { get; set; }
    public bool UseKeyguardAgent { get; set; } = true;
    public string? ExtraOptions { get; set; }
    [JsonIgnore] public string DisplayName => $"{Name}  ({User}@{Host}:{Port})";
    public ConnectionItem Clone() => (ConnectionItem)MemberwiseClone();
}

public sealed class AppData
{
    public List<ConnectionItem> Connections { get; set; } = new();
    public List<string> Folders { get; set; } = new() { "Servers" };
}
