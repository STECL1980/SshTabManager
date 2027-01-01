using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Wpf;
using Microsoft.Win32;

namespace SshTabManager;

public partial class MainWindow : Window, IDialogService, IScriptDialogs, IBackupDialogs
{
    private readonly MainViewModel _viewModel;
    private readonly AppPaths _paths;
    private readonly SessionTabs _tabs = new();
    private readonly ScriptsViewModel _scripts;
    private readonly SettingsViewModel _settings;
    private readonly BackupService _backup;
    private Window? _settingsWindow;
    private GridLength _sidebarWidth;
    private GridLength _scriptsWidth = new(320);

    public MainWindow()
    {
        // System language until the settings have been read.
        Loc.Current.Use(Loc.Resolve("system", CultureInfo.CurrentUICulture.TwoLetterISOLanguageName));
        _paths = AppPaths.Resolve(Path.GetDirectoryName(Environment.ProcessPath)!,
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
        _settings = new SettingsViewModel(_paths.SettingsFile, Warn);
        ApplySettings();
        InitializeComponent();
        DataContext = _viewModel = new MainViewModel(new ConnectionStore(_paths.ConnectionsFile), this);
        StatusLine.ToolTip = _paths.ConnectionsFile;
        ScriptPanel.DataContext = _scripts = new ScriptsViewModel(new ScriptStore(_paths.ScriptsFile), this,
            () => _tabs.Active is { IsRunning: true, View: TerminalView { CanRun: true } view } ? view : null,
            () => _tabs.Items.Where(t => t.IsRunning).Select(t => (TerminalView)t.View).Where(v => v.CanRun).ToList());
        var scriptView = CollectionViewSource.GetDefaultView(_scripts.Items);
        scriptView.Filter = item => _scripts.Matches((ScriptItem)item);
        _scripts.FilterChanged += scriptView.Refresh;
        _backup = new BackupService(_viewModel, _scripts, _settings, this, _paths.BackupDirectory);
        _settings.Changed += () => { ApplySettings(); Relocalize(); };
        TabStrip.ItemsSource = _tabs.Items;
        TabStrip.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedItemProperty,
            new Binding(nameof(SessionTabs.Active)) { Source = _tabs, Mode = BindingMode.TwoWay });
        _tabs.PropertyChanged += (_, _) => ShowActiveSession();
        PreviewKeyDown += OnShortcut;
        Closing += OnClosing;
        Loaded += (_, _) =>
        {
            if (_paths.Warning is { } pathWarning) Warn(pathWarning);
            if (_viewModel.LoadWarning is { } warning) Warn(warning);
            if (_scripts.LoadWarning is { } scriptWarning) Warn(scriptWarning);
        };
    }

    /// <summary>The window that dialogs belong to: the settings window while it is open.</summary>
    private Window DialogOwner => _settingsWindow ?? this;

    private void ApplySettings()
    {
        Loc.Current.Use(Loc.Resolve(_settings.Language, CultureInfo.CurrentUICulture.TwoLetterISOLanguageName));
#pragma warning disable WPF0001 // ThemeMode is still marked experimental
        Application.Current.ThemeMode = _settings.Theme switch
        {
            "light" => ThemeMode.Light,
            "dark" => ThemeMode.Dark,
            _ => ThemeMode.System
        };
#pragma warning restore WPF0001
    }

    // XAML texts follow by themselves; these are built in code.
    private void Relocalize()
    {
        _viewModel.Relocalize();
        _scripts.Relocalize();
        _backup.Relocalize();
        foreach (var tab in _tabs.Items) tab.Relocalize();
    }

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        var window = new SettingsWindow(_settings, _viewModel, _scripts, _backup) { Owner = this };
        _settingsWindow = window;
        try { window.ShowDialog(); }
        finally { _settingsWindow = null; }
    }

    public string? AskBackupSavePath()
    {
        var dialog = new SaveFileDialog
        {
            Title = Loc.T("Backup"), Filter = "JSON (*.json)|*.json", DefaultExt = ".json", AddExtension = true,
            FileName = $"ssh-tabmanager-backup-{DateTime.Now:yyyy-MM-dd}"
        };
        return dialog.ShowDialog(DialogOwner) == true ? dialog.FileName : null;
    }

    public string? AskBackupOpenPath()
    {
        var dialog = new OpenFileDialog { Title = Loc.T("RestoreTitle"), Filter = Loc.T("BackupFiles") + " (*.json)|*.json" };
        return dialog.ShowDialog(DialogOwner) == true ? dialog.FileName : null;
    }

    public RestoreMode AskRestoreMode(int connections, int scripts)
    {
        var dialog = new RestoreDialog(connections, scripts) { Owner = DialogOwner };
        dialog.ShowDialog();
        return dialog.Mode;
    }

    private void Tree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e) =>
        _viewModel.Selected = e.NewValue as TreeNode;

    private void Tree_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        // Only react to a double click on a connection, not on empty space or an expander.
        if (ItemAt(e.OriginalSource)?.DataContext is ConnectionNode node && ReferenceEquals(node, _viewModel.Selected))
            _viewModel.ConnectCommand.Execute(null);
    }

    // WPF does not select on right click: without this the menu would act on another entry.
    private void Tree_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (ItemAt(e.OriginalSource) is { } item)
        {
            item.IsSelected = true;
            item.Focus();
        }
        else if (_viewModel.Selected is { } selected)
        {
            selected.IsSelected = false; // empty space: "New connection" goes to the default folder
        }
    }

    // --- Drag and drop inside the tree ---
    private const string DragFormat = "SshTabManager.TreeNode";
    private TreeNode? _dragged;
    private FolderNode? _dropTarget;
    private Point _dragStart;

    private void Tree_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _dragStart = e.GetPosition(this);
        // The expander arrow must stay a simple click.
        _dragged = IsOnExpander(e.OriginalSource) ? null : ItemAt(e.OriginalSource)?.DataContext as TreeNode;
    }

    private void Tree_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (_dragged is null || e.LeftButton != MouseButtonState.Pressed) return;
        var moved = e.GetPosition(this) - _dragStart;
        if (Math.Abs(moved.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(moved.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        try { DragDrop.DoDragDrop((DependencyObject)sender, new DataObject(DragFormat, true), DragDropEffects.Move); }
        finally
        {
            _dragged = null;
            Highlight(null);
        }
    }

    private void Tree_DragOver(object sender, DragEventArgs e)
    {
        var target = ItemAt(e.OriginalSource)?.DataContext as TreeNode;
        var allowed = e.Data.GetDataPresent(DragFormat) && _viewModel.CanDrop(_dragged, target);
        e.Effects = allowed ? DragDropEffects.Move : DragDropEffects.None;
        Highlight(allowed ? target as FolderNode : null);
        e.Handled = true;
    }

    private void Tree_DragLeave(object sender, DragEventArgs e) => Highlight(null);

    private void Tree_Drop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        Highlight(null);
        if (!e.Data.GetDataPresent(DragFormat) || _dragged is not { } source) return;
        var target = ItemAt(e.OriginalSource)?.DataContext as TreeNode;
        // Rebuild the tree (and possibly show a message) after the drag operation has ended.
        Dispatcher.BeginInvoke(() => _viewModel.Drop(source, target));
    }

    private void Highlight(FolderNode? folder)
    {
        if (ReferenceEquals(folder, _dropTarget)) return;
        if (_dropTarget is not null) _dropTarget.IsDropTarget = false;
        _dropTarget = folder;
        if (folder is not null) folder.IsDropTarget = true;
    }

    private static bool IsOnExpander(object source)
    {
        for (var element = source as DependencyObject; element is not null and not TreeViewItem; element = ParentOf(element))
            if (element is System.Windows.Controls.Primitives.ToggleButton) return true;
        return false;
    }

    private static TreeViewItem? ItemAt(object source)
    {
        for (var element = source as DependencyObject; element is not null; element = ParentOf(element))
            if (element is TreeViewItem item) return item;
        return null;
    }

    private static DependencyObject? ParentOf(DependencyObject element) =>
        element is Visual ? VisualTreeHelper.GetParent(element) : LogicalTreeHelper.GetParent(element);

    public bool EditConnection(ConnectionItem item, string title) =>
        new ConnectionDialog(item) { Title = title, Owner = DialogOwner }.ShowDialog() == true;

    public string? AskFolderName(string title, string currentName)
    {
        var dialog = new TextEntryWindow(title, Loc.T("FolderName"), currentName) { Owner = DialogOwner };
        return dialog.ShowDialog() == true ? dialog.Value : null;
    }

    public bool EditScript(ScriptItem item, string title) =>
        new ScriptDialog(item, title) { Owner = DialogOwner }.ShowDialog() == true;

    public IReadOnlyDictionary<string, string>? AskValues(string scriptName, IReadOnlyList<string> labels)
    {
        var dialog = new ScriptValuesDialog(scriptName, labels) { Owner = DialogOwner };
        return dialog.ShowDialog() == true ? dialog.Values : null;
    }

    public string? AskScriptImportPath()
    {
        var dialog = new OpenFileDialog { Title = Loc.T("ImportScripts"), Filter = Loc.T("ScriptFiles") + " (*.json;*.xml)|*.json;*.xml" };
        return dialog.ShowDialog(DialogOwner) == true ? dialog.FileName : null;
    }

    public string? AskScriptExportPath()
    {
        var dialog = new SaveFileDialog
        {
            Title = Loc.T("ExportScripts"), Filter = TransferFilter,
            FileName = "ssh-tabmanager-scripts", DefaultExt = ".json", AddExtension = true
        };
        return dialog.ShowDialog(DialogOwner) == true ? dialog.FileName : null;
    }

    public bool AskTargets(string scriptName, TargetSelection selection) =>
        new TargetsDialog(scriptName, selection) { Owner = DialogOwner }.ShowDialog() == true;

    public bool ConfirmRun(string scriptName, string preview) =>
        new RunConfirmDialog(scriptName, preview) { Owner = DialogOwner }.ShowDialog() == true;

    public bool Confirm(string message) => MessageWindow.Show(DialogOwner, message, Loc.T("Confirm"), question: true);

    public void Warn(string message) => MessageWindow.Show(DialogOwner, message);

    private const string TransferFilter = "JSON (*.json)|*.json|XML (*.xml)|*.xml";

    public string? AskImportPath()
    {
        var dialog = new OpenFileDialog
        {
            Title = Loc.T("ImportConnections"),
            Filter = Loc.T("ConnectionFiles") + " (*.json;*.xml)|*.json;*.xml"
        };
        return dialog.ShowDialog(DialogOwner) == true ? dialog.FileName : null;
    }

    public string? AskExportPath()
    {
        var dialog = new SaveFileDialog
        {
            Title = Loc.T("ExportConnections"), Filter = TransferFilter,
            FileName = "ssh-tabmanager-connections", DefaultExt = ".json", AddExtension = true
        };
        return dialog.ShowDialog(DialogOwner) == true ? dialog.FileName : null;
    }

    public void OpenTerminal(ConnectionItem item)
    {
        var ssh = SshLocator.Find(Environment.GetFolderPath(Environment.SpecialFolder.System),
            Environment.GetEnvironmentVariable("PATH"), File.Exists);
        if (ssh is null) { Warn(Loc.T("SshMissing")); return; }

        List<string> arguments;
        try { arguments = SshCommandBuilder.BuildArguments(item); }
        catch (ArgumentException ex) { Warn(ex.Message); return; }

        var view = new TerminalView(ssh, arguments, _paths.BrowserDirectory);
        SessionHost.Children.Add(view);
        var tab = _tabs.Open(item.Name, view);
        view.SessionEnded += () => tab.IsRunning = false;
        view.ShortcutPressed += RunShortcut;
        view.Title = tab.Title;
        view.Connection = item.Clone();
        view.ScriptHeldBack += result => _scripts.AppendStatus(
            () => Loc.T(result == "inserted" ? "InsertedNoEnter" : "NotSentFullScreen", view.Title));
    }

    private void ShowActiveSession()
    {
        foreach (TerminalView view in SessionHost.Children)
            view.Visibility = ReferenceEquals(view, _tabs.Active?.View) ? Visibility.Visible : Visibility.Hidden;
        Welcome.Visibility = _tabs.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_tabs.Active is not { } tab) return;
        TabStrip.ScrollIntoView(tab);
        // Wait until the view is visible before moving the keyboard focus into it.
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () => (_tabs.Active?.View as TerminalView)?.FocusTerminal());
    }

    private void CloseTab(SessionTab tab)
    {
        if (tab.IsRunning && !Confirm(Loc.T("EndSession", tab.Title))) return;
        if (!_tabs.Items.Contains(tab)) return;
        var view = (TerminalView)tab.View;
        _tabs.Close(tab);
        SessionHost.Children.Remove(view);
        view.Dispose();
        ShowActiveSession();
    }

    private void CloseTab_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is SessionTab tab) CloseTab(tab);
    }

    private void Tab_PreviewMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Middle || ((FrameworkElement)sender).DataContext is not SessionTab tab) return;
        e.Handled = true;
        CloseTab(tab);
    }

    private void OnShortcut(object sender, KeyEventArgs e)
    {
        // Keys typed inside a terminal are reported by the page itself (see terminal.js).
        if (e.OriginalSource is WebView2 || !Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) return;
        var shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
        var name = e.Key switch
        {
            Key.Tab => shift ? "previousTab" : "nextTab",
            Key.W when shift => "closeTab",
            Key.B when shift => "toggleSidebar",
            Key.S when shift => "toggleScripts",
            _ => null
        };
        if (name is null) return;
        e.Handled = true;
        RunShortcut(name);
    }

    private void RunShortcut(string name)
    {
        switch (name)
        {
            case "nextTab": _tabs.Step(1); break;
            case "previousTab": _tabs.Step(-1); break;
            case "closeTab": if (_tabs.Active is { } tab) CloseTab(tab); break;
            case "toggleSidebar": ToggleSidebar(); break;
            case "toggleScripts": ToggleScripts(); break;
        }
    }

    private void Info_Click(object sender, RoutedEventArgs e) => new InfoWindow { Owner = DialogOwner }.ShowDialog();

    private void ToggleSidebar_Click(object sender, RoutedEventArgs e) => ToggleSidebar();

    private void ToggleSidebar()
    {
        var hide = Sidebar.Visibility == Visibility.Visible;
        if (hide) _sidebarWidth = SidebarColumn.Width;
        Sidebar.Visibility = Splitter.Visibility = hide ? Visibility.Collapsed : Visibility.Visible;
        SidebarColumn.MinWidth = hide ? 0 : 220;
        SidebarColumn.Width = hide ? new GridLength(0) : _sidebarWidth;
        (_tabs.Active?.View as TerminalView)?.FocusTerminal();
    }

    private void ToggleScripts_Click(object sender, RoutedEventArgs e) => ToggleScripts();

    private void ToggleScripts()
    {
        var hide = ScriptPanel.Visibility == Visibility.Visible;
        if (hide) _scriptsWidth = ScriptColumn.Width;
        ScriptPanel.Visibility = ScriptSplitter.Visibility = hide ? Visibility.Collapsed : Visibility.Visible;
        ScriptColumn.MinWidth = hide ? 0 : 240;
        ScriptColumn.Width = hide ? new GridLength(0) : _scriptsWidth;
        ScriptsButton.IsChecked = !hide;
        if (hide) (_tabs.Active?.View as TerminalView)?.FocusTerminal();
    }

    private void Scripts_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        // Double click edits; running is always a deliberate button or menu click.
        if (ItemsControl.ContainerFromElement((ItemsControl)sender, (DependencyObject)e.OriginalSource) is ListViewItem)
            _scripts.EditCommand.Execute(null);
    }

    private void Scripts_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Delete) return;
        e.Handled = true;
        _scripts.DeleteCommand.Execute(null);
    }

    private void RunActive_Click(object sender, RoutedEventArgs e)
    {
        _scripts.RunActiveCommand.Execute(null);
        (_tabs.Active?.View as TerminalView)?.FocusTerminal();
    }

    private void RunSelected_Click(object sender, RoutedEventArgs e)
    {
        _scripts.RunSelectedCommand.Execute(null);
        (_tabs.Active?.View as TerminalView)?.FocusTerminal();
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        var running = _tabs.Items.Count(t => t.IsRunning);
        if (running > 0 && !Confirm(Loc.T("QuitRunning", running)))
        {
            e.Cancel = true;
            return;
        }
        foreach (var tab in _tabs.Items) ((TerminalView)tab.View).Dispose();
    }
}
