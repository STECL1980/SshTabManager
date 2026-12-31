using Microsoft.Web.WebView2.Core;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

namespace SshTabManager;

public partial class TerminalView : UserControl, IDisposable, IScriptTarget
{
    private const string Origin = "https://terminal.local/";
    private readonly ConPtySession _session = new();
    private readonly SemaphoreSlim _credits = new(32, 32); // unacknowledged output chunks
    private readonly CancellationTokenSource _closing = new();
    private readonly string _executable;
    private readonly string _userDataFolder;
    private readonly IReadOnlyList<string> _arguments;
    private bool _initialized, _started, _ended, _disposed;

    public event Action? SessionEnded;
    public event Action<string>? ShortcutPressed;
    /// <summary>A script was only inserted or not sent at all ("inserted" or "skipped").</summary>
    public event Action<string>? ScriptHeldBack;

    public TerminalView(string executable, IReadOnlyList<string> arguments, string userDataFolder)
    {
        InitializeComponent();
        SessionEnded += () => _ended = true;
        _userDataFolder = userDataFolder;
        _executable = executable;
        _arguments = arguments;
        _session.OutputReceived += OnOutput; // subscribed before the process starts
        _session.Exited += code => Dispatcher.BeginInvoke(() =>
        {
            Post(new { type = "notice", text = $"[session ended, exit code {code}]" });
            SessionEnded?.Invoke();
        });
        Loaded += async (_, _) =>
        {
            if (_initialized) return;
            _initialized = true;
            await InitializeTerminalAsync();
        };
    }

    public string Title { get; set; } = "";
    /// <summary>The connection as it was when the session was opened.</summary>
    public ConnectionItem Connection { get; set; } = new();

    /// <summary>True once the process runs and until it ends.</summary>
    public bool CanRun => _started && !_ended && !_closing.IsCancellationRequested;

    public void Run(string script)
    {
        if (CanRun) Post(new { type = "run", text = script });
    }

    public void FocusTerminal()
    {
        if (_closing.IsCancellationRequested) return;
        Web.Focus();
        Post(new { type = "focus" });
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _closing.Cancel(); // releases a waiting reader thread
        _session.Dispose();
        Web.Dispose();
    }

    private async Task InitializeTerminalAsync()
    {
        try
        {
            var environment = await CoreWebView2Environment.CreateAsync(null, _userDataFolder);
            if (_closing.IsCancellationRequested) return;
            await Web.EnsureCoreWebView2Async(environment);
            if (_closing.IsCancellationRequested) return;

            var core = Web.CoreWebView2;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.AreBrowserAcceleratorKeysEnabled = false; // Ctrl+R, Ctrl+F, F5 belong to the shell
            core.AddWebResourceRequestedFilter(Origin + "*", CoreWebView2WebResourceContext.All);
            core.WebResourceRequested += (_, e) => e.Response = LoadAsset(environment, e.Request.Uri);
            core.NavigationStarting += (_, e) => e.Cancel = !e.Uri.StartsWith(Origin, StringComparison.Ordinal);
            core.NewWindowRequested += (_, e) => e.Handled = true;
            core.ProcessFailed += (_, _) =>
            {
                _closing.Cancel();
                _session.Dispose();
                SessionLabel.Text = "The terminal view crashed. Please close this tab and reconnect.";
                SessionEnded?.Invoke();
            };
            core.WebMessageReceived += OnWebMessage;
            core.Navigate(Origin + "terminal.html");
        }
        catch (Exception ex)
        {
            if (_closing.IsCancellationRequested) return;
            MessageWindow.Show(Window.GetWindow(this), $"Could not start the terminal view (is the WebView2 Runtime installed?)\n{ex.Message}", "Terminal error");
            SessionEnded?.Invoke();
        }
    }

    // Serves the terminal page from the embedded resources; nothing is unpacked or downloaded.
    private static CoreWebView2WebResourceResponse LoadAsset(CoreWebView2Environment environment, string uri)
    {
        var name = new Uri(uri).AbsolutePath.TrimStart('/');
        var stream = typeof(TerminalView).Assembly.GetManifestResourceStream("web/" + name);
        if (stream is null) return environment.CreateWebResourceResponse(null, 404, "Not Found", "");
        var type = Path.GetExtension(name) switch
        {
            ".html" => "text/html",
            ".js" => "text/javascript",
            ".css" => "text/css",
            _ => "text/plain"
        };
        return environment.CreateWebResourceResponse(stream, 200, "OK", $"Content-Type: {type}; charset=utf-8");
    }

    private void OnWebMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (!e.Source.StartsWith(Origin, StringComparison.Ordinal)) return;
        using var document = JsonDocument.Parse(e.WebMessageAsJson);
        var message = document.RootElement;
        switch (message.GetProperty("type").GetString())
        {
            case "ready" when !_started:
                _started = true;
                try
                {
                    _session.Start(_executable, _arguments,
                        message.GetProperty("cols").GetInt32(), message.GetProperty("rows").GetInt32());
                    if (IsVisible) FocusTerminal(); // never steal the focus from another tab
                }
                catch (Exception ex)
                {
                    Post(new { type = "notice", text = $"Could not start the session: {ex.Message}" });
                    SessionEnded?.Invoke();
                }
                break;
            case "input":
                _session.Write(message.GetProperty("data").GetString() ?? "");
                break;
            case "resize":
                _session.Resize(message.GetProperty("cols").GetInt32(), message.GetProperty("rows").GetInt32());
                break;
            case "copy":
                // A session in a background tab must not replace the clipboard unnoticed.
                if (message.TryGetProperty("remote", out _) && !IsVisible) break;
                CopyToClipboard(message.GetProperty("text").GetString() ?? "");
                break;
            case "paste":
                if (ReadClipboard() is { Length: > 0 } clipboard) Post(new { type = "paste", text = clipboard });
                break;
            case "confirmPaste":
                var text = message.GetProperty("text").GetString() ?? "";
                var removed = message.GetProperty("removed").GetInt32();
                // Leave the WebView2 callback before opening a dialog.
                Dispatcher.BeginInvoke(() =>
                {
                    if (PasteWindow.Show(Window.GetWindow(this), text, removed) is { } confirmed)
                        Post(new { type = "pasteConfirmed", text = confirmed });
                    FocusTerminal();
                });
                break;
            case "script":
                ScriptHeldBack?.Invoke(message.GetProperty("result").GetString() ?? "");
                break;
            case "shortcut":
                var name = message.GetProperty("name").GetString() ?? "";
                // Leave the WebView2 callback first: the handler may show a dialog or dispose this view.
                Dispatcher.BeginInvoke(() => ShortcutPressed?.Invoke(name));
                break;
            case "ack":
                if (_credits.CurrentCount < 32) _credits.Release();
                break;
        }
    }

    // Another program can hold the clipboard open for a moment; that must not end the app.
    private static void CopyToClipboard(string text)
    {
        if (text.Length == 0) return;
        try { Clipboard.SetText(text); }
        catch (System.Runtime.InteropServices.ExternalException) { }
    }

    private static string ReadClipboard()
    {
        try { return Clipboard.ContainsText() ? Clipboard.GetText() : ""; }
        catch (System.Runtime.InteropServices.ExternalException) { return ""; }
    }

    // Runs on the reader thread. Waiting here slows ssh down instead of flooding the UI.
    private void OnOutput(byte[] bytes)
    {
        try { _credits.Wait(_closing.Token); }
        catch (OperationCanceledException) { return; } // closing: drain and discard
        var data = Convert.ToBase64String(bytes);
        Dispatcher.BeginInvoke(() => Post(new { type = "output", data }));
    }

    private void Post(object message)
    {
        if (!_closing.IsCancellationRequested)
            Web.CoreWebView2?.PostWebMessageAsJson(JsonSerializer.Serialize(message));
    }

    private void Clear_Click(object sender, RoutedEventArgs e)
    {
        Post(new { type = "clear" });
        FocusTerminal();
    }
}
