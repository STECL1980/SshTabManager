using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Input;

namespace SshTabManager;

public interface IDialogService
{
    bool EditConnection(ConnectionItem item, string title);
    string? AskFolderName(string title, string currentName);
    bool Confirm(string message);
    void Warn(string message);
    void OpenTerminal(ConnectionItem item);
    string? AskImportPath();
    string? AskExportPath();
}

public abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    protected void Raise([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new(name));
}

public abstract class TreeNode : Observable
{
    private bool _selected, _expanded = true;
    public abstract string Header { get; }
    public bool IsSelected { get => _selected; set { _selected = value; Raise(); } }
    public bool IsExpanded { get => _expanded; set { _expanded = value; Raise(); } }
}

public sealed class FolderNode(string path) : TreeNode
{
    private bool _dropTarget;
    public string Path { get; } = path;
    public string Name => FolderTree.Name(Path);
    public override string Header => "📁 " + Name;
    public bool IsDropTarget { get => _dropTarget; set { _dropTarget = value; Raise(); } }
    public ObservableCollection<TreeNode> Children { get; } = new(); // subfolders first, then connections
}

public sealed class ConnectionNode(ConnectionItem item) : TreeNode
{
    public ConnectionItem Item { get; } = item;
    public override string Header => "🖥 " + Item.Name;
}

public sealed class RelayCommand(Action execute, Func<bool>? canExecute = null) : ICommand
{
    public event EventHandler? CanExecuteChanged;
    public bool CanExecute(object? parameter) => canExecute?.Invoke() ?? true;
    public void Execute(object? parameter) { if (CanExecute(parameter)) execute(); }
    public void Refresh() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}

public sealed class MainViewModel : Observable
{
    private readonly ConnectionStore _store;
    private readonly IDialogService _dialogs;
    private readonly AppData _data;
    private TreeNode? _selected;
    private string _status;

    public MainViewModel(ConnectionStore store, IDialogService dialogs)
    {
        _store = store;
        _dialogs = dialogs;
        (_data, var warning) = store.Load();
        LoadWarning = warning;
        _status = $"Loaded {_data.Connections.Count} connection(s) · local configuration";

        AddConnectionCommand = new(AddConnection);
        AddFolderCommand = new(() => AddFolder(""));
        AddSubfolderCommand = new(() => { if (Selected is FolderNode f) AddFolder(f.Path); }, () => Selected is FolderNode);
        RenameFolderCommand = new(RenameFolder, IsChangeableFolder);
        DeleteFolderCommand = new(Delete, IsChangeableFolder);
        EditCommand = new(Edit, () => Selected is ConnectionNode);
        ConnectCommand = new(Connect, () => Selected is ConnectionNode);
        ImportCommand = new(Import);
        DeleteConnectionCommand = new(Delete, () => Selected is ConnectionNode); // never deletes a folder
        ExportCommand = new(Export, () => _data.Connections.Count > 0);
        Rebuild(null, null);
    }

    public string? LoadWarning { get; }
    public ObservableCollection<FolderNode> Folders { get; } = new();
    public RelayCommand AddConnectionCommand { get; }
    public RelayCommand AddFolderCommand { get; }
    public RelayCommand AddSubfolderCommand { get; }
    public RelayCommand RenameFolderCommand { get; }
    public RelayCommand DeleteFolderCommand { get; }
    public RelayCommand EditCommand { get; }
    public RelayCommand ConnectCommand { get; }
    public RelayCommand ImportCommand { get; }
    public RelayCommand DeleteConnectionCommand { get; }
    public RelayCommand ExportCommand { get; }

    public TreeNode? Selected
    {
        get => _selected;
        set
        {
            _selected = value;
            Raise(); Raise(nameof(SelectedName)); Raise(nameof(SelectedTarget));
            EditCommand.Refresh(); ConnectCommand.Refresh();
            ExportCommand.Refresh();
            DeleteConnectionCommand.Refresh();
            AddSubfolderCommand.Refresh(); RenameFolderCommand.Refresh(); DeleteFolderCommand.Refresh();
        }
    }

    public string Status { get => _status; private set { _status = value; Raise(); } }

    public string SelectedName => Selected switch
    {
        ConnectionNode n => n.Item.Name,
        FolderNode f => f.Name,
        _ => "—"
    };

    public string SelectedTarget => Selected switch
    {
        ConnectionNode { Item: var c } => $"{c.User}@{c.Host} · port {c.Port} · folder: {c.Folder}",
        FolderNode f => $"Folder: {f.Path}",
        _ => "No connection selected"
    };

    private void AddConnection()
    {
        var item = new ConnectionItem
        {
            Folder = Selected switch
            {
                FolderNode f => f.Path,
                ConnectionNode n => n.Item.Folder,
                _ => ConnectionStore.DefaultFolder
            }
        };
        if (!_dialogs.EditConnection(item, "New connection")) return;
        _data.Connections.Add(item);
        Commit(item, null);
    }

    private void Edit()
    {
        if (Selected is not ConnectionNode { Item: var original }) return;
        var copy = original.Clone();
        if (!_dialogs.EditConnection(copy, "Edit connection")) return;
        _data.Connections[_data.Connections.IndexOf(original)] = copy;
        Commit(copy, null);
    }

    private bool IsChangeableFolder() =>
        Selected is FolderNode f && !FolderTree.Same(f.Path, ConnectionStore.DefaultFolder);

    private string? AskValidFolderName(string title, string current)
    {
        var name = _dialogs.AskFolderName(title, current)?.Trim();
        if (string.IsNullOrEmpty(name)) return null;
        if (!name.Contains(FolderTree.Separator)) return name;
        _dialogs.Warn("A folder name must not contain '/'.");
        return null;
    }

    private void AddFolder(string parent)
    {
        if (AskValidFolderName(parent.Length == 0 ? "New folder" : "New subfolder", "") is not { } name) return;
        var path = FolderTree.Combine(parent, name);
        _data.Folders.Add(path);
        Commit(null, path);
    }

    private void RenameFolder()
    {
        if (Selected is not FolderNode f || AskValidFolderName("Rename folder", f.Name) is not { } name || name == f.Name) return;
        Relocate(f.Path, FolderTree.Combine(FolderTree.Parent(f.Path), name));
    }

    private void Relocate(string folder, string target)
    {
        var collapsed = CollapsedFolders();
        if (FolderTree.Relocate(_data, folder, target) is { } error)
        {
            _dialogs.Warn(error);
            return;
        }
        // Keep the expanded state of the moved branch.
        Commit(null, target, collapsed.Select(p => FolderTree.IsSameOrBelow(p, folder) ? target + p[folder.Length..] : p));
    }

    private static string TargetFolder(TreeNode? target) => target switch
    {
        FolderNode f => f.Path,
        ConnectionNode c => c.Item.Folder,
        _ => ""
    };

    /// <summary>Whether dragging source onto target (null = empty space) would change something.</summary>
    public bool CanDrop(TreeNode? source, TreeNode? target) => source switch
    {
        ConnectionNode c => target is not null && !FolderTree.Same(c.Item.Folder, TargetFolder(target)),
        FolderNode f => FolderTree.CanMove(f.Path, TargetFolder(target)),
        _ => false
    };

    public void Drop(TreeNode source, TreeNode? target)
    {
        if (!CanDrop(source, target)) return;
        if (source is ConnectionNode c)
        {
            c.Item.Folder = TargetFolder(target);
            Commit(c.Item, null);
        }
        else if (source is FolderNode f)
        {
            Relocate(f.Path, FolderTree.Combine(TargetFolder(target), f.Name));
        }
    }

    private void Delete()
    {
        switch (Selected)
        {
            case ConnectionNode n:
                if (!_dialogs.Confirm($"Delete connection '{n.Item.Name}'?")) return;
                _data.Connections.Remove(n.Item);
                break;
            case FolderNode f when IsChangeableFolder():
                if (_data.Connections.Any(c => FolderTree.IsSameOrBelow(c.Folder, f.Path)))
                {
                    _dialogs.Warn("Move or delete the connections in this folder and its subfolders first.");
                    return;
                }
                var subfolders = _data.Folders.Count(p => FolderTree.IsSameOrBelow(p, f.Path)) - 1;
                var extra = subfolders > 0 ? $" and {subfolders} empty subfolder(s)" : "";
                if (!_dialogs.Confirm($"Delete folder '{f.Name}'{extra}?")) return;
                _data.Folders.RemoveAll(p => FolderTree.IsSameOrBelow(p, f.Path));
                break;
            default:
                return;
        }
        Commit(null, null);
    }

    private void Connect()
    {
        if (Selected is not ConnectionNode { Item: var item }) return;
        _dialogs.OpenTerminal(item);
    }

    private void Export()
    {
        if (_dialogs.AskExportPath() is not { } path) return;
        try
        {
            ConnectionTransfer.Export(_data, path);
            Status = $"Exported {_data.Connections.Count} connection(s)";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            _dialogs.Warn($"Export failed:\n{ex.Message}");
        }
    }

    private void Import()
    {
        if (_dialogs.AskImportPath() is not { } path) return;
        AppData source;
        try { source = ConnectionTransfer.Read(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            _dialogs.Warn($"Import failed:\n{ex.Message}");
            return;
        }

        // Extra options such as ProxyCommand start programs on this computer.
        var risky = source.Connections.Where(c => !string.IsNullOrWhiteSpace(c.ExtraOptions)).ToList();
        if (risky.Count > 0 && !_dialogs.Confirm(
                $"{risky.Count} connection(s) contain extra OpenSSH options. Such options can run programs on this computer:\n\n" +
                string.Join("\n", risky.Take(5).Select(c => $"{c.Name}: {c.ExtraOptions}")) +
                (risky.Count > 5 ? "\n…" : "") +
                "\n\nKeep these options? Choose No to import the connections without them."))
            foreach (var connection in risky) connection.ExtraOptions = null;

        var result = ConnectionTransfer.Merge(_data, source);
        Commit(null, null);
        _dialogs.Warn($"Imported: {result.Added}\nAlready present: {result.Duplicates}\nInvalid (skipped): {result.Invalid}");
    }

    private void Commit(ConnectionItem? select, string? selectFolder, IEnumerable<string>? collapsed = null)
    {
        var closed = (collapsed ?? CollapsedFolders()).ToList();
        ConnectionStore.Normalize(_data);
        try
        {
            _store.Save(_data);
            Status = $"Saved locally · {_data.Connections.Count} connection(s)";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status = "NOT saved";
            _dialogs.Warn($"Could not save the configuration:\n{ex.Message}");
        }
        Rebuild(select, selectFolder, closed);
    }

    private IEnumerable<FolderNode> AllFolders(IEnumerable<TreeNode> nodes) =>
        nodes.OfType<FolderNode>().SelectMany(f => AllFolders(f.Children).Prepend(f));

    private List<string> CollapsedFolders() => AllFolders(Folders).Where(f => !f.IsExpanded).Select(f => f.Path).ToList();

    private void Rebuild(ConnectionItem? select, string? selectFolder, IEnumerable<string>? collapsed = null)
    {
        var closed = (collapsed ?? []).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var nodes = new Dictionary<string, FolderNode>(StringComparer.OrdinalIgnoreCase);
        TreeNode? selection = null;
        var roots = new List<FolderNode>();

        // Sorted by depth, so that a parent always exists before its children.
        foreach (var path in _data.Folders.OrderBy(p => p.Count(ch => ch == FolderTree.Separator))
                     .ThenBy(FolderTree.Name, StringComparer.OrdinalIgnoreCase))
        {
            var folder = nodes[path] = new FolderNode(path) { IsExpanded = !closed.Contains(path) };
            if (FolderTree.Parent(path) is { Length: > 0 } parent) nodes[parent].Children.Add(folder);
            else roots.Add(folder);
            if (selectFolder is not null && FolderTree.Same(path, selectFolder)) selection = folder;
        }
        foreach (var item in _data.Connections.OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase))
        {
            var node = new ConnectionNode(item);
            nodes[item.Folder].Children.Add(node);
            if (ReferenceEquals(item, select)) selection = node;
        }

        // Make sure the selection is visible.
        var reveal = selection is ConnectionNode c ? c.Item.Folder
            : selection is FolderNode f ? FolderTree.Parent(f.Path) : "";
        for (; reveal.Length > 0; reveal = FolderTree.Parent(reveal)) nodes[reveal].IsExpanded = true;

        Folders.Clear();
        foreach (var root in roots) Folders.Add(root);
        if (selection is not null) selection.IsSelected = true;
        Selected = selection;
    }
}
