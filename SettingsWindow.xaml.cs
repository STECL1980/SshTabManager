using System.ComponentModel;
using System.Windows;

namespace SshTabManager;

/// <summary>Changes take effect and are saved immediately, so there is only "Close".</summary>
public partial class SettingsWindow : Window
{
    private readonly BackupService _backup;
    private readonly INotifyPropertyChanged[] _sources;
    private readonly PropertyChangedEventHandler _showResult;

    public SettingsWindow(SettingsViewModel settings, MainViewModel connections, ScriptsViewModel scripts, BackupService backup)
    {
        InitializeComponent();
        _backup = backup;
        DataContext = new { Settings = settings, Connections = connections, Scripts = scripts };
        _sources = [connections, scripts, backup];
        _showResult = (sender, e) =>
        {
            if (e.PropertyName != nameof(MainViewModel.Status)) return;
            Result.Text = sender switch
            {
                MainViewModel m => m.Status,
                ScriptsViewModel s => s.Status,
                BackupService b => b.Status,
                _ => ""
            };
        };
        foreach (var source in _sources) source.PropertyChanged += _showResult;
        // The closed combo box keeps the old text of the selected entry: select it again.
        PropertyChangedEventHandler languageChanged = (_, _) => Dispatcher.BeginInvoke(() =>
        {
            var index = LanguageBox.SelectedIndex;
            LanguageBox.SelectedIndex = -1;
            LanguageBox.SelectedIndex = index;
            Result.Text = "";
        });
        Loc.Current.PropertyChanged += languageChanged;
        Closed += (_, _) =>
        {
            Loc.Current.PropertyChanged -= languageChanged;
            foreach (var source in _sources) source.PropertyChanged -= _showResult;
        };
    }

    private void Create_Click(object sender, RoutedEventArgs e) => _backup.Create();

    private void Restore_Click(object sender, RoutedEventArgs e) => _backup.Restore();
}
