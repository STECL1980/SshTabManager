namespace SshTabManager;

/// <summary>Text handling for the paste confirmation.</summary>
public static class PasteText
{
    public static string ForEditor(string text) => Lines(text).Replace("\n", "\r\n");

    /// <summary>
    /// What to paste after the user has checked the text, or null if nothing is left.
    /// "Run" keeps its meaning even if the last line break was deleted while editing.
    /// </summary>
    public static string? Confirmed(string original, string edited)
    {
        var result = Lines(edited);
        if (string.IsNullOrWhiteSpace(result)) return null;
        return Lines(original).EndsWith('\n') && !result.EndsWith('\n') ? result + "\n" : result;
    }

    private static string Lines(string text) => text.Replace("\r\n", "\n").Replace('\r', '\n');
}
