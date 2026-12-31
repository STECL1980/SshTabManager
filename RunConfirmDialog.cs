using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SshTabManager;

/// <summary>Shows the finished text and its targets. Cancel is the default.</summary>
public sealed class RunConfirmDialog : Window
{
    public RunConfirmDialog(string scriptName, string preview)
    {
        Title = $"Run '{scriptName}'?";
        Width = 680; Height = 440; MinWidth = 420; MinHeight = 260;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SetResourceReference(BackgroundProperty, "SolidBackgroundFillColorBaseBrush");

        var label = new TextBlock { Text = "This will run on the server:", Margin = new Thickness(0, 0, 0, 10) };
        var text = new TextBox
        {
            Text = PasteText.ForEditor(preview), IsReadOnly = true,
            AcceptsReturn = true, TextWrapping = TextWrapping.NoWrap,
            FontFamily = new FontFamily("Cascadia Mono, Consolas"),
            VerticalContentAlignment = VerticalAlignment.Top,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };

        var run = new Button { Content = "Run", MinWidth = 90, Margin = new Thickness(3) };
        run.Click += (_, _) => DialogResult = true;
        var cancel = new Button { Content = "Cancel", IsDefault = true, IsCancel = true, MinWidth = 90, Margin = new Thickness(3) };
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 10, 0, 0)
        };
        buttons.Children.Add(run);
        buttons.Children.Add(cancel);

        var panel = new DockPanel { Margin = new Thickness(16) };
        DockPanel.SetDock(label, Dock.Top);
        DockPanel.SetDock(buttons, Dock.Bottom);
        panel.Children.Add(label);
        panel.Children.Add(buttons);
        panel.Children.Add(text);
        Content = panel;
        Loaded += (_, _) => cancel.Focus();
    }
}
