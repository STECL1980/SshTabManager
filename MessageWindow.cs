using System.Windows;
using System.Windows.Controls;

namespace SshTabManager;

/// <summary>Replacement for MessageBox, which stays white in dark mode.</summary>
public sealed class MessageWindow : Window
{
    private MessageWindow(string title, string message, bool question)
    {
        Title = title;
        Width = 440;
        SizeToContent = SizeToContent.Height;
        MaxHeight = 600;
        ResizeMode = ResizeMode.NoResize;
        SetResourceReference(BackgroundProperty, "SolidBackgroundFillColorBaseBrush");

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        if (question)
        {
            var yes = new Button { Content = Loc.T("Yes"), MinWidth = 85, Margin = new Thickness(3) };
            yes.Click += (_, _) => DialogResult = true;
            buttons.Children.Add(yes);
        }
        // "No" is the default, so that pressing Enter never deletes or ends anything.
        buttons.Children.Add(new Button
        {
            Content = Loc.T(question ? "No" : "Ok"), IsDefault = true, IsCancel = true, MinWidth = 85, Margin = new Thickness(3)
        });

        var panel = new StackPanel { Margin = new Thickness(20) };
        panel.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 18) });
        panel.Children.Add(buttons);
        Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }

    public static bool Show(Window? owner, string message, string title = "SSH TabManager", bool question = false)
    {
        var window = new MessageWindow(title, message, question)
        {
            WindowStartupLocation = owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner
        };
        if (owner is not null) window.Owner = owner;
        return window.ShowDialog() == true;
    }
}
