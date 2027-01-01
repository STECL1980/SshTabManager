using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;

namespace SshTabManager;

/// <summary>Tick single sessions, a connection folder or all of them.</summary>
public sealed class TargetsDialog : Window
{
    public TargetsDialog(string scriptName, TargetSelection selection)
    {
        Title = Loc.T("RunIn", scriptName);
        Width = 460; SizeToContent = SizeToContent.Height; MaxHeight = 600;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SetResourceReference(BackgroundProperty, "SolidBackgroundFillColorBaseBrush");

        var list = new StackPanel();
        list.Children.Add(Heading(Loc.T("ByFolder")));
        foreach (var group in selection.Groups) list.Children.Add(Box(group, nameof(group.IsChecked), group.Label));
        list.Children.Add(Heading(Loc.T("Sessions")));
        foreach (var session in selection.Sessions)
            list.Children.Add(Box(session, nameof(session.IsSelected), $"{session.Title}  ·  {session.Folder}"));

        var run = new Button { Content = Loc.T("Run"), MinWidth = 90, Margin = new Thickness(3) };
        run.SetBinding(IsEnabledProperty, new Binding(nameof(selection.HasSelection)) { Source = selection, Mode = BindingMode.OneWay });
        run.Click += (_, _) => DialogResult = true;
        var cancel = new Button { Content = Loc.T("Cancel"), IsDefault = true, IsCancel = true, MinWidth = 90, Margin = new Thickness(3) };
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 10, 0, 0)
        };
        buttons.Children.Add(run);
        buttons.Children.Add(cancel);

        var panel = new DockPanel { Margin = new Thickness(16) };
        DockPanel.SetDock(buttons, Dock.Bottom);
        panel.Children.Add(buttons);
        panel.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Content = panel;
        Loaded += (_, _) => cancel.Focus();
    }

    private static TextBlock Heading(string text) =>
        new() { Text = text, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 6, 0, 4) };

    private static CheckBox Box(object source, string property, string label)
    {
        // A TextBlock keeps underscores in names; a plain string would treat them as access keys.
        var box = new CheckBox { Content = new TextBlock { Text = label } };
        box.SetBinding(ToggleButton.IsCheckedProperty, new Binding(property) { Source = source, Mode = BindingMode.TwoWay });
        return box;
    }
}
