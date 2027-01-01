using System.IO;
using System.Text.Json;

namespace SshTabManager;

public sealed class AppSettings
{
    /// <summary>"system", "de" or "en".</summary>
    public string Language { get; set; } = "system";
    /// <summary>"system", "light" or "dark".</summary>
    public string Theme { get; set; } = "system";

    public AppSettings Normalized() => new()
    {
        Language = Language is "de" or "en" ? Language : "system",
        Theme = Theme is "light" or "dark" ? Theme : "system"
    };
}

/// <summary>Every change is saved immediately; a missing or damaged file means the defaults.</summary>
public sealed class SettingsViewModel : Observable
{
    private readonly string _file;
    private readonly Action<string> _warn;
    private AppSettings _settings = new();

    public SettingsViewModel(string file, Action<string> warn)
    {
        _file = file;
        _warn = warn;
        try
        {
            if (File.Exists(file))
                _settings = (JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(file)) ?? new()).Normalized();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
    }

    /// <summary>Language or theme have changed and have to be applied.</summary>
    public event Action? Changed;

    public AppSettings Snapshot => _settings.Normalized();

    public string Language
    {
        get => _settings.Language;
        set { if (value is not null) Apply(new() { Language = value, Theme = Theme }); }
    }

    public string Theme
    {
        get => _settings.Theme;
        set { if (value is not null) Apply(new() { Language = Language, Theme = value }); }
    }

    // One property per radio button.
    public bool IsLight { get => Theme == "light"; set { if (value) Theme = "light"; } }
    public bool IsDark { get => Theme == "dark"; set { if (value) Theme = "dark"; } }
    public bool IsSystemTheme { get => Theme == "system"; set { if (value) Theme = "system"; } }

    public bool Apply(AppSettings settings)
    {
        var next = settings.Normalized();
        if (next.Language == Language && next.Theme == Theme) return true;
        _settings = next;
        Changed?.Invoke();
        Raise(nameof(Language)); Raise(nameof(Theme));
        Raise(nameof(IsLight)); Raise(nameof(IsDark)); Raise(nameof(IsSystemTheme));
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_file))!);
            File.WriteAllText(_file + ".tmp", JsonSerializer.Serialize(_settings, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(_file + ".tmp", _file, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _warn(Loc.T("SettingsSaveFailed", ex.Message));
            return false;
        }
    }
}
