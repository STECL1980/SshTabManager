using System.Collections.ObjectModel;
using System.IO;

namespace SshTabManager;

public interface IScriptDialogs
{
    bool EditScript(ScriptItem item, string title);
    bool Confirm(string message);
    void Warn(string message);
}

/// <summary>A terminal session that can run a script.</summary>
public interface IScriptTarget
{
    string Title { get; }
    void Run(string script);
}

public sealed class ScriptsViewModel : Observable
{
    private readonly ScriptStore _store;
    private readonly IScriptDialogs _dialogs;
    private readonly Func<IScriptTarget?> _active;
    private readonly Func<IReadOnlyList<IScriptTarget>> _running;
    private ScriptItem? _selected;
    private string _status = "";

    /// <param name="active">The session in the visible tab, or null if it is not running.</param>
    /// <param name="running">All sessions that are still running.</param>
    public ScriptsViewModel(ScriptStore store, IScriptDialogs dialogs,
        Func<IScriptTarget?> active, Func<IReadOnlyList<IScriptTarget>> running)
    {
        _store = store;
        _dialogs = dialogs;
        _active = active;
        _running = running;
        (var scripts, LoadWarning) = store.Load();
        Items = new(scripts);

        AddCommand = new(Add);
        EditCommand = new(Edit, () => Selected is not null);
        DeleteCommand = new(Delete, () => Selected is not null);
        RunActiveCommand = new(RunActive, () => Selected is not null);
        RunAllCommand = new(RunAll, () => Selected is not null);
    }

    public string? LoadWarning { get; }
    public ObservableCollection<ScriptItem> Items { get; }
    public RelayCommand AddCommand { get; }
    public RelayCommand EditCommand { get; }
    public RelayCommand DeleteCommand { get; }
    public RelayCommand RunActiveCommand { get; }
    public RelayCommand RunAllCommand { get; }
    public string Status { get => _status; set { _status = value; Raise(); } }

    public ScriptItem? Selected
    {
        get => _selected;
        set
        {
            _selected = value;
            Raise();
            EditCommand.Refresh(); DeleteCommand.Refresh(); RunActiveCommand.Refresh(); RunAllCommand.Refresh();
        }
    }

    private void Add()
    {
        var item = new ScriptItem();
        if (!_dialogs.EditScript(item, "New script")) return;
        Items.Add(item);
        Selected = item;
        Save();
    }

    private void Edit()
    {
        if (Selected is not { } current) return;
        var copy = current.Clone();
        if (!_dialogs.EditScript(copy, "Edit script")) return;
        var index = Items.IndexOf(current);
        if (index < 0) return;
        Items[index] = copy; // a new object, so that the list shows the changes
        Selected = copy;
        Save();
    }

    private void Delete()
    {
        if (Selected is not { } current || !_dialogs.Confirm($"Delete the script '{current.Name}'?")) return;
        Items.Remove(current);
        Selected = null;
        Save();
    }

    private void RunActive()
    {
        if (Script() is not { } script) return;
        if (_active() is not { } target) { Status = "No running session in the active tab."; return; }
        Status = $"Sent '{Selected!.Name}' to {target.Title}.";
        target.Run(script);
    }

    private void RunAll()
    {
        if (Script() is not { } script) return;
        var targets = _running();
        if (targets.Count == 0) { Status = "No running session."; return; }
        var name = Selected!.Name;
        var list = string.Join("\n", targets.Select(t => "• " + t.Title));
        if (!_dialogs.Confirm($"Run '{name}' in {targets.Count} session(s)?\n\n{list}")) return;
        Status = $"Sent '{name}' to {targets.Count} session(s).";
        foreach (var target in targets) target.Run(script);
    }

    private string? Script()
    {
        var script = Selected is null ? "" : ScriptText.Clean(Selected.Text);
        return script.Length == 0 ? null : script;
    }

    private void Save()
    {
        try
        {
            _store.Save(Items);
            Status = $"Saved · {Items.Count} script(s)";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status = "Scripts NOT saved";
            _dialogs.Warn($"Could not save the scripts:\n{ex.Message}");
        }
    }
}
