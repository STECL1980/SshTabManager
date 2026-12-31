namespace SshTabManager;

/// <summary>Folders are stored as paths such as "Servers/Production/Web". "" is the root level.</summary>
public static class FolderTree
{
    public const char Separator = '/';

    public static string Clean(string? path) => string.Join(Separator,
        (path ?? "").Split(Separator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

    public static string Name(string path) => path[(path.LastIndexOf(Separator) + 1)..];

    public static string Parent(string path) =>
        path.LastIndexOf(Separator) is var i && i < 0 ? "" : path[..i];

    public static string Combine(string parent, string name) => parent.Length == 0 ? name : parent + Separator + name;

    public static bool Same(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);

    public static bool IsSameOrBelow(string path, string ancestor) =>
        Same(path, ancestor) || path.StartsWith(ancestor + Separator, StringComparison.OrdinalIgnoreCase);

    public static bool CanMove(string folder, string newParent) =>
        !Same(folder, ConnectionStore.DefaultFolder) &&
        !(newParent.Length > 0 && IsSameOrBelow(newParent, folder)) &&
        !Same(Parent(folder), newParent);

    /// <summary>Renames or moves a folder with everything in it. Returns an error message or null.</summary>
    public static string? Relocate(AppData data, string folder, string target)
    {
        if (Same(folder, ConnectionStore.DefaultFolder)) return "The default folder cannot be renamed or moved.";
        if (!Same(folder, target))
        {
            if (IsSameOrBelow(target, folder)) return "A folder cannot be moved into itself.";
            // Never merge two folders silently.
            if (data.Folders.Any(f => Same(f, target))) return $"A folder named '{Name(target)}' already exists there.";
        }
        string Replace(string path) => IsSameOrBelow(path, folder) ? target + path[folder.Length..] : path;
        data.Folders = data.Folders.Select(Replace).ToList();
        foreach (var c in data.Connections) c.Folder = Replace(c.Folder);
        return null;
    }
}
