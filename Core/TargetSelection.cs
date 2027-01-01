namespace SshTabManager;

/// <summary>Which of the running sessions get a script. Nothing is selected at the start.</summary>
public sealed class TargetSelection : Observable
{
    public sealed class Session(IScriptTarget target) : Observable
    {
        private bool _selected;
        public IScriptTarget Target { get; } = target;
        public string Title => Target.Title;
        public string Folder => Target.Connection.Folder;
        public bool IsSelected { get => _selected; set { if (_selected == value) return; _selected = value; Raise(); } }
    }

    /// <summary>A connection folder including its subfolders; an empty path stands for all sessions.</summary>
    public sealed class Group : Observable
    {
        private readonly List<Session> _members;

        public Group(string path, List<Session> members)
        {
            Path = path;
            _members = members;
            foreach (var session in members) session.PropertyChanged += (_, _) => Raise(nameof(IsChecked));
        }

        public string Path { get; }
        public string Label => $"{(Path.Length == 0 ? Loc.T("AllSessions") : Path)} ({_members.Count})";

        /// <summary>null if only some of the sessions are selected.</summary>
        public bool? IsChecked
        {
            get => _members.All(s => s.IsSelected) ? true : _members.Any(s => s.IsSelected) ? null : false;
            set { foreach (var session in _members) session.IsSelected = value == true; }
        }
    }

    public TargetSelection(IEnumerable<IScriptTarget> targets)
    {
        Sessions = targets.Select(t => new Session(t)).ToList();
        foreach (var session in Sessions)
            session.PropertyChanged += (_, _) => { Raise(nameof(Selected)); Raise(nameof(HasSelection)); };

        // Every folder level that contains a running session.
        var paths = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var session in Sessions)
        {
            var path = "";
            foreach (var segment in session.Folder.Split(FolderTree.Separator, StringSplitOptions.RemoveEmptyEntries))
                paths.Add(path = FolderTree.Combine(path, segment));
        }
        Groups = new[] { new Group("", Sessions.ToList()) }
            .Concat(paths.Select(p => new Group(p, Sessions.Where(s => IsInside(s.Folder, p)).ToList())))
            .ToList();
    }

    public IReadOnlyList<Session> Sessions { get; }
    public IReadOnlyList<Group> Groups { get; }
    public IReadOnlyList<IScriptTarget> Selected => Sessions.Where(s => s.IsSelected).Select(s => s.Target).ToList();
    public bool HasSelection => Sessions.Any(s => s.IsSelected);

    private static bool IsInside(string folder, string path) =>
        FolderTree.Same(folder, path) ||
        folder.StartsWith(path + FolderTree.Separator, StringComparison.OrdinalIgnoreCase);
}
