using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SshTabManager;

/// <summary>Shows the text that is about to run, so that it can be checked and corrected.</summary>
public sealed class PasteWindow : Window
{
    private readonly TextBox _text;

    private PasteWindow(string text, int removed)
    {
        Title = "Paste";
        Width = 680; Height = 440; MinWidth = 420; MinHeight = 260;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SetResourceReference(BackgroundProperty, "SolidBackgroundFillColorBaseBrush");

        var hint = "This text will run on the server immediately. Check it before you continue.";
        if (removed > 0) hint += $"\n{removed} invisible control character(s) were removed.";
        var label = new TextBlock { Text = hint, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) };

        _text = new TextBox
        {
            Text = PasteText.ForEditor(text),
            AcceptsReturn = true, AcceptsTab = true, TextWrapping = TextWrapping.NoWrap,
            FontFamily = new FontFamily("Cascadia Mono, Consolas"),
            VerticalContentAlignment = VerticalAlignment.Top,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };

        var run = new Button { Content = "Run", MinWidth = 90, Margin = new Thickness(3) };
        run.Click += (_, _) => DialogResult = true;
        // Cancel is the default and has the focus, so that a stray Enter runs nothing.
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
        panel.Children.Add(_text);
        Content = panel;
        Loaded += (_, _) => cancel.Focus();
    }

    /// <summary>Returns the text to paste, or null if the user cancelled.</summary>
    public static string? Show(Window? owner, string text, int removed)
    {
        var window = new PasteWindow(text, removed);
        if (owner is not null) window.Owner = owner;
        return window.ShowDialog() == true ? PasteText.Confirmed(text, window._text.Text) : null;
    }
}
