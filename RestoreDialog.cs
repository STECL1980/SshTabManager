using System.Windows;
using System.Windows.Controls;

namespace SshTabManager;

/// <summary>Add from a backup or replace everything with it.</summary>
public sealed class RestoreDialog : Window
{
    public RestoreMode Mode { get; private set; } = RestoreMode.Cancel;

    public RestoreDialog(int connections, int scripts)
    {
        Title = Loc.T("RestoreTitle");
        Width = 480; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SetResourceReference(BackgroundProperty, "SolidBackgroundFillColorBaseBrush");

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(Choice("Add", RestoreMode.Add));
        buttons.Children.Add(Choice("Replace", RestoreMode.Replace));
        // Cancel is the default: a stray Enter changes nothing.
        var cancel = new Button { Content = Loc.T("Cancel"), IsDefault = true, IsCancel = true, MinWidth = 90, Margin = new Thickness(3) };
        buttons.Children.Add(cancel);

        var panel = new StackPanel { Margin = new Thickness(20) };
        panel.Children.Add(new TextBlock
        {
            Text = Loc.T("RestoreQuestion", connections, scripts), TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 18)
        });
        panel.Children.Add(buttons);
        Content = panel;
        Loaded += (_, _) => cancel.Focus();
    }

    private Button Choice(string key, RestoreMode mode)
    {
        var button = new Button { Content = Loc.T(key), MinWidth = 90, Margin = new Thickness(3) };
        button.Click += (_, _) => { Mode = mode; DialogResult = true; };
        return button;
    }
}
