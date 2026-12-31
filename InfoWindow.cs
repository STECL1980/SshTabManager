using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace SshTabManager;

/// <summary>Version and link to the source code.</summary>
public sealed class InfoWindow : Window
{
    private const string RepositoryUrl = "https://github.com/STECL1980/SshTabManager/";

    // "mark-github-16" from GitHub's icon set @primer/octicons (MIT). The GitHub logo is a
    // trademark of GitHub and is used here only to link to the repository.
    private const string GitHubMark =
        "M6.766 11.328c-2.063-.25-3.516-1.734-3.516-3.656 0-.781.281-1.625.75-2.188-.203-.515-.172-1.609.063-2.062.625-.078 1.468.25 1.968.703.594-.187 1.219-.281 1.985-.281.765 0 1.39.094 1.953.265.484-.437 1.344-.765 1.969-.687.218.422.25 1.515.046 2.047.5.593.766 1.39.766 2.203 0 1.922-1.453 3.375-3.547 3.64.531.344.89 1.094.89 1.954v1.625c0 .468.391.734.86.547C13.781 14.359 16 11.53 16 8.03 16 3.61 12.406 0 7.984 0 3.563 0 0 3.61 0 8.031a7.88 7.88 0 0 0 5.172 7.422c.422.156.828-.125.828-.547v-1.25c-.219.094-.5.156-.75.156-1.031 0-1.64-.562-2.078-1.609-.172-.422-.36-.672-.719-.719-.187-.015-.25-.093-.25-.187 0-.188.313-.328.625-.328.453 0 .844.281 1.25.86.313.452.64.655 1.031.655s.641-.14 1-.5c.266-.265.47-.5.657-.656";

    public InfoWindow()
    {
        Title = "About SSH TabManager";
        Width = 440; SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SetResourceReference(BackgroundProperty, "SolidBackgroundFillColorBaseBrush");

        var version = typeof(InfoWindow).Assembly.GetName().Version?.ToString(3) ?? "?";

        var mark = new Path { Data = Geometry.Parse(GitHubMark), Width = 16, Height = 16, Margin = new Thickness(0, 0, 8, 0) };
        // Follows light and dark mode.
        mark.SetResourceReference(Shape.FillProperty, "TextFillColorPrimaryBrush");
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        content.Children.Add(mark);
        content.Children.Add(new TextBlock { Text = "STECL1980/SshTabManager" });
        var link = new Button
        {
            Content = content, ToolTip = RepositoryUrl,
            HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(12, 6, 12, 6)
        };
        link.Click += (_, _) => OpenRepository();

        var close = new Button
        {
            Content = "Close", IsDefault = true, IsCancel = true, MinWidth = 90,
            HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0)
        };

        var panel = new StackPanel { Margin = new Thickness(20) };
        panel.Children.Add(new TextBlock { Text = "SSH TabManager", FontSize = 20, FontWeight = FontWeights.SemiBold });
        panel.Children.Add(new TextBlock { Text = $"Version {version}", Margin = new Thickness(0, 2, 0, 12) });
        panel.Children.Add(new TextBlock
        {
            Text = "SSH sessions in tabs, using Windows OpenSSH and the Keyguard SSH agent.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12)
        });
        panel.Children.Add(link);
        panel.Children.Add(close);
        Content = panel;
        Loaded += (_, _) => close.Focus();
    }

    private void OpenRepository()
    {
        try { Process.Start(new ProcessStartInfo(RepositoryUrl) { UseShellExecute = true }); }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            MessageWindow.Show(this, $"Could not open the browser. The address is:\n{RepositoryUrl}\n\n{ex.Message}");
        }
    }
}
