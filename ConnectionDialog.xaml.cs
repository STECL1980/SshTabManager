using System.Windows;

namespace SshTabManager;

public partial class ConnectionDialog : Window
{
    private readonly ConnectionItem _item;

    public ConnectionDialog(ConnectionItem item)
    {
        InitializeComponent();
        _item = item;
        NameBox.Text = item.Name; HostBox.Text = item.Host; PortBox.Text = item.Port.ToString();
        UserBox.Text = item.User; FolderBox.Text = item.Folder; AgentBox.IsChecked = item.UseKeyguardAgent;
        PipeBox.Text = item.IdentityAgent ?? ""; ExtraBox.Text = item.ExtraOptions ?? "";
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var candidate = new ConnectionItem
        {
            Name = NameBox.Text.Trim(), Host = HostBox.Text.Trim(), User = UserBox.Text.Trim(),
            Port = int.TryParse(PortBox.Text, out var port) ? port : 0,
            Folder = string.IsNullOrWhiteSpace(FolderBox.Text) ? ConnectionStore.DefaultFolder : FolderBox.Text.Trim(),
            UseKeyguardAgent = AgentBox.IsChecked == true,
            IdentityAgent = string.IsNullOrWhiteSpace(PipeBox.Text) ? null : PipeBox.Text.Trim(),
            ExtraOptions = string.IsNullOrWhiteSpace(ExtraBox.Text) ? null : ExtraBox.Text.Trim()
        };
        if (SshCommandBuilder.Validate(candidate) is { } error)
        {
            MessageWindow.Show(this, error, Loc.T("InvalidConnection"));
            return;
        }
        _item.Name = candidate.Name; _item.Host = candidate.Host; _item.User = candidate.User;
        _item.Port = candidate.Port; _item.Folder = candidate.Folder;
        _item.UseKeyguardAgent = candidate.UseKeyguardAgent;
        _item.IdentityAgent = candidate.IdentityAgent; _item.ExtraOptions = candidate.ExtraOptions;
        DialogResult = true;
    }
}
