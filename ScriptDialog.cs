using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SshTabManager;

/// <summary>Plain text editor for one script.</summary>
public sealed class ScriptDialog : Window
{
    private readonly TextBox _name, _text;
    private readonly string _originalName, _originalText;

    public ScriptDialog(ScriptItem item, string title)
    {
        Title = title;
        Width = 760; Height = 520; MinWidth = 420; MinHeight = 300;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SetResourceReference(BackgroundProperty, "SolidBackgroundFillColorBaseBrush");

        _name = new TextBox { Text = item.Name, Margin = new Thickness(0, 4, 0, 10) };
        _text = new TextBox
        {
            Text = PasteText.ForEditor(item.Text),
            AcceptsReturn = true, AcceptsTab = true, TextWrapping = TextWrapping.NoWrap,
            FontFamily = new FontFamily("Cascadia Mono, Consolas"),
            VerticalContentAlignment = VerticalAlignment.Top,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        _originalName = _name.Text;
        _originalText = _text.Text;

        var top = new StackPanel();
        top.Children.Add(new TextBlock { Text = "Name" });
        top.Children.Add(_name);
        top.Children.Add(new TextBlock { Text = "Script (stored as plain text: do not enter passwords). Placeholders: {{host}} {{user}} {{port}} {{name}} {{?Label}}", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) });

        var save = new Button { Content = "Save", IsDefault = true, MinWidth = 90, Margin = new Thickness(3) };
        save.Click += (_, _) =>
        {
            var name = _name.Text.Trim();
            var script = ScriptText.Clean(_text.Text);
            if (name.Length == 0 || string.IsNullOrWhiteSpace(script))
            {
                MessageWindow.Show(this, "Please enter a name and a script.", "Incomplete script");
                return;
            }
            item.Name = name;
            item.Text = script;
            DialogResult = true;
        };
        var cancel = new Button { Content = "Cancel", IsCancel = true, MinWidth = 90, Margin = new Thickness(3) };
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 10, 0, 0)
        };
        buttons.Children.Add(save);
        buttons.Children.Add(cancel);

        var panel = new DockPanel { Margin = new Thickness(16) };
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(buttons, Dock.Bottom);
        panel.Children.Add(top);
        panel.Children.Add(buttons);
        panel.Children.Add(_text);
        Content = panel;
        Loaded += (_, _) => (item.Name.Length == 0 ? _name : _text).Focus();
    }

    // Esc or the close button must not silently throw away a longer script.
    protected override void OnClosing(CancelEventArgs e)
    {
        if (DialogResult != true && (_name.Text != _originalName || _text.Text != _originalText))
            e.Cancel = !MessageWindow.Show(this, "Discard your changes?", "Confirm", question: true);
        base.OnClosing(e);
    }
}
