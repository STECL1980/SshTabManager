using System.Collections.ObjectModel;
using System.IO;

namespace SshTabManager;

public interface IScriptDialogs
{
    bool EditScript(ScriptItem item, string title);
    bool Confirm(string message);
    void Warn(string message);
    /// <summary>Asks for the {{?Label}} values; null if cancelled.</summary>
    IReadOnlyDictionary<string, string>? AskValues(string scriptName, IReadOnlyList<string> labels);
    string? AskScriptImportPath();
    string? AskScriptExportPath();
}

/// <summary>A terminal session that can run a script.</summary>
public interface IScriptTarget
{
    string Title { get; }
    ConnectionItem Connection { get; }
    bool CanRun { get; }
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
        ImportCommand = new(Import);
        ExportCommand = new(Export, () => Items.Count > 0);
    }

    public string? LoadWarning { get; }
    public ObservableCollection<ScriptItem> Items { get; }
    public RelayCommand AddCommand { get; }
    public RelayCommand EditCommand { get; }
    public RelayCommand DeleteCommand { get; }
    public RelayCommand RunActiveCommand { get; }
    public RelayCommand RunAllCommand { get; }
    public RelayCommand ImportCommand { get; }
    public RelayCommand ExportCommand { get; }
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
        if (Selected is not { } script) return;
        if (_active() is not { } target) { Status = "No running session in the active tab."; return; }
        Send(script, [target], confirm: false);
    }

    private void RunAll()
    {
        if (Selected is not { } script) return;
        var targets = _running();
        if (targets.Count == 0) { Status = "No running session."; return; }
        Send(script, targets, confirm: true);
    }

    private void Send(ScriptItem script, IReadOnlyList<IScriptTarget> targets, bool confirm)
    {
        var text = ScriptText.Clean(script.Text);
        if (string.IsNullOrWhiteSpace(text)) return;

        IReadOnlyDictionary<string, string> answers = new Dictionary<string, string>();
        var labels = ScriptPlaceholders.Questions(text);
        if (labels.Count > 0)
        {
            if (_dialogs.AskValues(script.Name, labels) is not { } given) return;
            answers = given;
        }

        if (confirm)
        {
            var list = string.Join("\n", targets.Select(t => "• " + t.Title));
            if (!_dialogs.Confirm($"Run '{script.Name}' in {targets.Count} session(s)?\n\n{list}")) return;
        }

        // Everything is prepared before the first send: either all sessions get the script or none.
        List<(IScriptTarget Target, string Text)> prepared;
        try
        {
            prepared = targets.Where(t => t.CanRun)
                .Select(t => (t, ScriptText.Clean(ScriptPlaceholders.Expand(text, t.Connection, answers)))).ToList();
        }
        catch (ArgumentException ex) { _dialogs.Warn(ex.Message); return; }

        if (prepared.Count == 0) { Status = "The session has ended. Nothing was sent."; return; }
        Status = prepared.Count == 1
            ? $"Sent '{script.Name}' to {prepared[0].Target.Title}."
            : $"Sent '{script.Name}' to {prepared.Count} session(s).";
        foreach (var (target, expanded) in prepared) target.Run(expanded);
    }

    private void Import()
    {
        if (_dialogs.AskScriptImportPath() is not { } path) return;
        try
        {
            var (added, duplicates, invalid) = ScriptTransfer.Merge(Items, ScriptTransfer.Read(path));
            foreach (var item in added) Items.Add(item);
            if (added.Count > 0 && !Save()) return;
            Status = $"Imported {added.Count} script(s), {duplicates} duplicate(s), {invalid} invalid." +
                     (added.Count > 0 ? " Check imported scripts before running them." : "");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            _dialogs.Warn($"Import failed:\n{ex.Message}");
        }
    }

    private void Export()
    {
        if (_dialogs.AskScriptExportPath() is not { } path) return;
        try
        {
            ScriptTransfer.Export(Items, path);
            Status = $"Exported {Items.Count} script(s)";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            _dialogs.Warn($"Export failed:\n{ex.Message}");
        }
    }

    private bool Save()
    {
        ExportCommand.Refresh();
        try
        {
            _store.Save(Items);
            Status = $"Saved · {Items.Count} script(s)";
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status = "Scripts NOT saved";
            _dialogs.Warn($"Could not save the scripts:\n{ex.Message}");
            return false;
        }
    }
}
