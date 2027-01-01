using System.Collections.ObjectModel;

namespace SshTabManager;

public sealed class SessionTab(string title, object view) : Observable
{
    private bool _running = true;
    public string Title { get; } = title;
    public object View { get; } = view;
    public string Header => IsRunning ? Title : Title + " " + Loc.T("Ended");
    public void Relocalize() => Raise(nameof(Header));
    public bool IsRunning { get => _running; set { _running = value; Raise(); Raise(nameof(Header)); } }
}

public sealed class SessionTabs : Observable
{
    private SessionTab? _active;
    public ObservableCollection<SessionTab> Items { get; } = new();
    public SessionTab? Active { get => _active; set { _active = value; Raise(); } }

    public SessionTab Open(string name, object view)
    {
        var title = name;
        for (var i = 2; Items.Any(t => t.Title == title); i++) title = $"{name} ({i})";
        var tab = new SessionTab(title, view);
        Items.Add(tab);
        Active = tab;
        return tab;
    }

    public void Close(SessionTab tab)
    {
        var index = Items.IndexOf(tab);
        if (index < 0) return;
        var previous = Active;
        Items.RemoveAt(index); // a bound list may reset Active here
        Active = previous != tab ? previous
            : Items.Count == 0 ? null
            : Items[Math.Min(index, Items.Count - 1)];
    }

    public void Step(int delta)
    {
        if (Items.Count == 0) return;
        var index = Active is null ? 0 : Items.IndexOf(Active);
        Active = Items[((index + delta) % Items.Count + Items.Count) % Items.Count];
    }
}
