using System.Windows;
using System.Windows.Controls;

namespace SshTabManager;

public sealed class TextEntryWindow : Window
{
    private readonly TextBox _text;
    public string Value => _text.Text;
    public TextEntryWindow(string title, string prompt, string value = "")
    {
        Title = title; Width = 360; SizeToContent = SizeToContent.Height;
        SetResourceReference(BackgroundProperty, "SolidBackgroundFillColorBaseBrush"); ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var panel = new StackPanel { Margin = new Thickness(18) };
        panel.Children.Add(new TextBlock { Text = prompt });
        _text = new TextBox { Margin = new Thickness(0, 8, 0, 12), Padding = new Thickness(6), Text = value };
        Loaded += (_, _) => { _text.Focus(); _text.SelectAll(); };
        panel.Children.Add(_text);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var ok = new Button { Content = Loc.T("Ok"), IsDefault = true, MinWidth = 75, Margin = new Thickness(3) };
        var cancel = new Button { Content = Loc.T("Cancel"), IsCancel = true, MinWidth = 75, Margin = new Thickness(3) };
        ok.Click += (_, _) => DialogResult = true;
        buttons.Children.Add(ok); buttons.Children.Add(cancel); panel.Children.Add(buttons);
        Content = panel;
    }
}
