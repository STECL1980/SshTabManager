using System.Windows;
using System.Windows.Controls;

namespace SshTabManager;

/// <summary>One input field for each {{?Label}} of a script.</summary>
public sealed class ScriptValuesDialog : Window
{
    private readonly List<(string Label, TextBox Box)> _fields = new();

    public ScriptValuesDialog(string scriptName, IReadOnlyList<string> labels)
    {
        Title = scriptName;
        Width = 460; SizeToContent = SizeToContent.Height; MaxHeight = 600;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SetResourceReference(BackgroundProperty, "SolidBackgroundFillColorBaseBrush");

        var fields = new StackPanel();
        foreach (var label in labels)
        {
            var box = new TextBox { Margin = new Thickness(0, 4, 0, 10) };
            _fields.Add((label, box));
            fields.Children.Add(new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap });
            fields.Children.Add(box);
        }

        var run = new Button { Content = Loc.T("Run"), IsDefault = true, MinWidth = 90, Margin = new Thickness(3) };
        run.Click += (_, _) =>
        {
            // An empty value can change what a command does (rm -r /var/{{?folder}}).
            if (_fields.FirstOrDefault(f => string.IsNullOrWhiteSpace(f.Box.Text)).Box is { } empty) empty.Focus();
            else DialogResult = true;
        };
        var cancel = new Button { Content = Loc.T("Cancel"), IsCancel = true, MinWidth = 90, Margin = new Thickness(3) };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(run);
        buttons.Children.Add(cancel);

        var panel = new DockPanel { Margin = new Thickness(16) };
        DockPanel.SetDock(buttons, Dock.Bottom);
        panel.Children.Add(buttons);
        panel.Children.Add(new ScrollViewer { Content = fields, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Content = panel;
        Loaded += (_, _) => _fields[0].Box.Focus();
    }

    public IReadOnlyDictionary<string, string> Values => _fields.ToDictionary(f => f.Label, f => f.Box.Text);
}
