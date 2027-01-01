using System.Text;
using SshTabManager;

var failed = 0;
var total = 0;
void Check(string name, bool ok)
{
    total++;
    if (!ok) failed++;
    Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {name}");
}

// --- Windows command line quoting ---
Check("plain argument stays unquoted", CommandLine.Quote(@"C:\keys\id") == @"C:\keys\id");
Check("path with spaces", CommandLine.Quote(@"C:\my keys\id") == "\"C:\\my keys\\id\"");
Check("trailing backslash is doubled", CommandLine.Quote(@"a b\") == "\"a b\\\\\"");
Check("embedded quote is escaped", CommandLine.Quote("say \"hi\"") == "\"say \\\"hi\\\"\"");
Check("empty argument", CommandLine.Quote("") == "\"\"");
Check("split keeps quoted groups", CommandLine.Split("-i \"C:\\my keys\\id\" -v").SequenceEqual(["-i", @"C:\my keys\id", "-v"]));
var threw = false;
try { CommandLine.Split("-o \"oops"); } catch (FormatException) { threw = true; }
Check("unterminated quote is rejected", threw);

// --- ssh arguments ---
var item = new ConnectionItem { Name = "web", Host = "srv.lan", User = "admin", Port = 2222 };
var sshArgs = SshCommandBuilder.BuildArguments(item);
Check("default argument list", string.Join('|', sshArgs) ==
    "-p|2222|-o|IdentityAgent=//./pipe/keyguard-ssh-agent|-o|IdentitiesOnly=no|--|admin@srv.lan");
item.IdentityAgent = @"\\.\pipe\keyguard-ssh-agent";
Check("old backslash override is converted", SshCommandBuilder.BuildArguments(item)[3] == "IdentityAgent=//./pipe/keyguard-ssh-agent");
item.IdentityAgent = null;
item.UseKeyguardAgent = false;
Check("agent can be switched off", !SshCommandBuilder.BuildArguments(item).Contains("-o"));
item.User = "-oProxyCommand=calc";
Check("option injection via user is rejected", SshCommandBuilder.Validate(item) is not null);
item.User = "admin"; item.Host = "a b";
Check("host with space is rejected", SshCommandBuilder.Validate(item) is not null);

// --- ssh.exe lookup ---
var system = Path.GetFullPath("sys");
var git = Path.GetFullPath("git");
var systemSsh = Path.Combine(system, "OpenSSH", "ssh.exe");
var gitSsh = Path.Combine(git, "ssh.exe");
Check("Windows OpenSSH wins over PATH", SshLocator.Find(system, git, p => p == systemSsh || p == gitSsh) == systemSsh);
Check("PATH is the fallback", SshLocator.Find(system, git, p => p == gitSsh) == gitSsh);
Check("relative PATH entries are ignored", SshLocator.Find(system, ".", _ => false) is null &&
    SshLocator.Find(system, ".", p => p == Path.Combine(".", "ssh.exe")) is null);

// --- storage ---
var dir = Directory.CreateTempSubdirectory("ksm").FullName;
var file = Path.Combine(dir, "connections.json");
var store = new ConnectionStore(file);
var (data, warning) = store.Load();
Check("missing file gives defaults", warning is null && data.Folders.SequenceEqual(["Servers"]));
data.Connections.Add(new ConnectionItem { Name = "a", Host = "h", User = "u" });
store.Save(data);
store.Save(data);
Check("round trip, backup kept, no temp file", store.Load().Data.Connections.Count == 1 &&
    File.Exists(file + ".bak") && !File.Exists(file + ".tmp"));
File.WriteAllText(file, "{ broken");
(data, warning) = store.Load();
var copies = Directory.GetFiles(dir, "*.corrupt-*.json");
Check("damaged file is copied aside", warning is not null && copies.Length == 1 && File.ReadAllText(copies[0]) == "{ broken");
File.WriteAllText(file, "{\"Connections\":null,\"Folders\":null}");
Check("null lists are repaired", store.Load().Data.Connections.Count == 0);
var mixed = ConnectionStore.Normalize(new AppData
{
    Folders = ["servers", "Lab", "LAB"],
    Connections = [new() { Folder = "lab" }, new() { Folder = "New" }, new() { Folder = "new" }]
});
Check("folders are unique ignoring case", mixed.Folders.SequenceEqual(["Servers", "Lab", "New"]) &&
    mixed.Connections.Select(c => c.Folder).SequenceEqual(["Lab", "New", "New"]));

// --- view model ---
File.Delete(file);
var ui = new FakeDialogs();
var vm = new MainViewModel(new ConnectionStore(file), ui);
Check("nothing selected: edit/delete/connect disabled",
    !vm.EditCommand.CanExecute(null) && !vm.DeleteFolderCommand.CanExecute(null) && !vm.ConnectCommand.CanExecute(null));
ui.Edit = c => { c.Name = "web"; c.Host = "srv"; c.User = "me"; };
vm.AddConnectionCommand.Execute(null);
Check("new connection is selected and saved", vm.Selected is ConnectionNode { Item.Name: "web", IsSelected: true } &&
    new ConnectionStore(file).Load().Data.Connections.Count == 1);
ui.Edit = c => c.Name = "web2";
vm.EditCommand.Execute(null);
Check("edit replaces the entry", vm.SelectedName == "web2");
vm.ConnectCommand.Execute(null);
Check("connect opens the selected entry", ui.Opened?.Name == "web2");
Check("context menu delete is enabled for a connection", vm.DeleteConnectionCommand.CanExecute(null));
ui.Folder = "Lab";
vm.AddFolderCommand.Execute(null);
Check("context menu delete never removes a folder", !vm.DeleteConnectionCommand.CanExecute(null));
Check("after adding a folder it is the selection", vm.Selected is FolderNode { Name: "Lab" });
ui.Answer = false;
vm.DeleteFolderCommand.Execute(null);
Check("delete can be cancelled", vm.Folders.Any(f => f.Name == "Lab"));
ui.Answer = true;
vm.DeleteFolderCommand.Execute(null);
Check("after delete there is no invisible selection", vm.Selected is null && !vm.DeleteFolderCommand.CanExecute(null));
vm.Selected = vm.Folders.Single(f => f.Name == "Servers");
Check("default folder cannot be deleted", !vm.DeleteFolderCommand.CanExecute(null));

// --- tabs ---
var tabs = new SessionTabs();
var one = tabs.Open("web", new());
var two = tabs.Open("web", new());
var three = tabs.Open("db", new());
Check("duplicate names are numbered", two.Title == "web (2)" && tabs.Active == three);
tabs.Step(1);
Check("next tab wraps around", tabs.Active == one);
tabs.Step(-1);
Check("previous tab wraps around", tabs.Active == three);
tabs.Active = two;
tabs.Close(one);
Check("closing a background tab keeps the active one", tabs.Active == two);
tabs.Close(two);
Check("closing the active tab selects the neighbour", tabs.Active == three);
three.IsRunning = false;
Check("ended sessions are marked", three.Header == "db (ended)");
tabs.Close(three);
tabs.Step(1);
Check("closing the last tab leaves nothing active", tabs.Active is null && tabs.Items.Count == 0);

// --- import / export ---
var full = ConnectionStore.Normalize(new AppData
{
    Folders = ["Empty"],
    Connections = [new() { Name = "ä <&>", Host = "h", User = "u", Port = 2200, Folder = "Lab",
        UseKeyguardAgent = false, IdentityAgent = "//./pipe/x", ExtraOptions = "-o ProxyCommand=\"calc\"" }]
});
foreach (var extension in new[] { ".json", ".xml" })
{
    var path = Path.Combine(dir, "export" + extension);
    ConnectionTransfer.Export(full, path);
    ConnectionTransfer.Export(full, path); // overwriting works
    var read = ConnectionTransfer.Read(path);
    var c = read.Connections.Single();
    Check($"{extension} round trip", read.Folders.SequenceEqual(full.Folders) && c.Name == "ä <&>" && c.Port == 2200 &&
        c.Folder == "Lab" && !c.UseKeyguardAgent && c.IdentityAgent == "//./pipe/x" && c.ExtraOptions == full.Connections[0].ExtraOptions);
    var target = ConnectionStore.Normalize(new AppData());
    var first = ConnectionTransfer.Merge(target, ConnectionTransfer.Read(path));
    var second = ConnectionTransfer.Merge(target, ConnectionTransfer.Read(path));
    Check($"{extension} second import adds nothing", first.Added == 1 && second is { Added: 0, Duplicates: 1 } && target.Connections.Count == 1);
}
bool Rejected(string name, string content)
{
    var path = Path.Combine(dir, name);
    File.WriteAllText(path, content);
    try { ConnectionTransfer.Read(path); return false; }
    catch (InvalidDataException) { return true; }
}
Check("foreign JSON is rejected", Rejected("x.json", "{\"a\":1}") && Rejected("y.json", "[]") && Rejected("z.json", "nope"));
Check("foreign XML and DTDs are rejected", Rejected("x.xml", "<a/>") &&
    Rejected("y.xml", "<!DOCTYPE x [<!ENTITY e \"e\">]><SshTabManager/>"));
var bad = new AppData { Connections = [new() { Name = "n", Host = "-oX", User = "u" }] };
Check("invalid entries are skipped", ConnectionTransfer.Merge(new AppData(), bad) is { Added: 0, Invalid: 1 });
var fresh = new MainViewModel(new ConnectionStore(Path.Combine(dir, "other.json")),
    new FakeDialogs { Answer = false, Path = Path.Combine(dir, "export.xml") });
Check("export is disabled without connections", !fresh.ExportCommand.CanExecute(null));
fresh.ImportCommand.Execute(null);
var imported = new ConnectionStore(Path.Combine(dir, "other.json")).Load().Data.Connections.Single();
Check("declined options are removed on import", imported.ExtraOptions is null && fresh.ExportCommand.CanExecute(null));

// --- portable paths and embedded page ---
var exe = Path.Combine(dir, "app");
var local = Path.Combine(dir, "local");
Directory.CreateDirectory(Path.Combine(local, "KeyguardSshManager"));
File.WriteAllText(Path.Combine(local, "KeyguardSshManager", "connections.json"), "old");
var paths = AppPaths.Resolve(exe, local);
Check("portable data next to the exe", paths.ConnectionsFile == Path.Combine(exe, "data", "connections.json") && paths.Warning is null);
Check("old connections are copied once", File.ReadAllText(paths.ConnectionsFile) == "old");
File.WriteAllText(paths.ConnectionsFile, "new");
Check("existing portable data is not overwritten", File.ReadAllText(AppPaths.Resolve(exe, local).ConnectionsFile) == "new");
var blocked = Path.Combine(dir, "blocked");
File.WriteAllText(blocked, ""); // a file where a directory would be needed
var fallback = AppPaths.Resolve(blocked, local);
Check("unusable program folder falls back with a warning",
    fallback.DataDirectory == Path.Combine(local, "SshTabManager") && fallback.Warning is not null);
var assets = typeof(FakeDialogs).Assembly.GetManifestResourceNames();
Check("terminal page is embedded", new[] { "terminal.html", "terminal.js", "xterm.js", "xterm.css", "addon-fit.js" }
    .All(n => assets.Contains("web/" + n)));

// --- nested folders and drag & drop ---
var nestedFile = Path.Combine(dir, "nested.json");
var d = new FakeDialogs();
var tree = new MainViewModel(new ConnectionStore(nestedFile), d);
FolderNode Find(string path)
{
    IEnumerable<FolderNode> All(IEnumerable<TreeNode> n) => n.OfType<FolderNode>().SelectMany(f => All(f.Children).Prepend(f));
    return All(tree.Folders).Single(f => f.Path == path);
}
AppData Saved() => new ConnectionStore(nestedFile).Load().Data;
d.Folder = "Lab"; tree.AddFolderCommand.Execute(null);
d.Folder = "Web"; tree.AddSubfolderCommand.Execute(null);
Check("subfolder is created and selected", tree.Selected is FolderNode { Path: "Lab/Web" });
d.Edit = c => { c.Name = "n1"; c.Host = "h"; c.User = "u"; };
tree.AddConnectionCommand.Execute(null);
var n1 = (ConnectionNode)tree.Selected!;
Check("connection goes into the selected folder", n1.Item.Folder == "Lab/Web" && Find("Lab/Web").Children.Contains(n1));
Check("missing levels are added", ConnectionStore.Normalize(new AppData { Folders = [" a / b//c "] }).Folders
    .SequenceEqual(["Servers", "a", "a/b", "a/b/c"]));
tree.Selected = Find("Lab"); d.Folder = "Prod"; Find("Lab/Web").IsExpanded = false;
tree.RenameFolderCommand.Execute(null);
Check("rename takes subfolders and connections along",
    Saved().Connections.Single().Folder == "Prod/Web" && !Saved().Folders.Any(f => f.StartsWith("Lab")));
Check("rename keeps the collapsed state", !Find("Prod/Web").IsExpanded);
Check("folder cannot be dropped into itself", !tree.CanDrop(Find("Prod"), Find("Prod/Web")) && !tree.CanDrop(Find("Prod"), Find("Prod")));
Check("default folder cannot be dragged", !tree.CanDrop(Find("Servers"), Find("Prod")));
tree.Drop(Find("Prod"), Find("Servers"));
Check("drag folder into folder", Saved().Connections.Single().Folder == "Servers/Prod/Web");
var dragged = (ConnectionNode)Find("Servers/Prod/Web").Children.Single();
tree.Drop(dragged, Find("Servers"));
Check("drag connection into folder", Saved().Connections.Single().Folder == "Servers" && tree.SelectedName == "n1");
Check("connection cannot be dropped on empty space", !tree.CanDrop(tree.Selected, null));
tree.Drop(Find("Servers/Prod/Web"), null);
Check("drop folder on empty space moves it to the top", tree.Folders.Any(f => f.Path == "Web"));
d.Folder = "Web"; tree.Selected = Find("Servers/Prod"); tree.AddSubfolderCommand.Execute(null);
var warnings = d.Warnings;
tree.Drop(Find("Web"), Find("Servers/Prod"));
Check("folders with the same name are never merged", d.Warnings == warnings + 1 && tree.Folders.Any(f => f.Path == "Web"));
d.Folder = "a/b"; tree.AddFolderCommand.Execute(null);
Check("slash in a folder name is refused", d.Warnings == warnings + 2);
tree.Selected = Find("Servers/Prod"); tree.DeleteFolderCommand.Execute(null);
Check("empty branch can be deleted", Saved().Folders.OrderBy(f => f).SequenceEqual(["Servers", "Web"]));

// --- paste confirmation ---
Check("editor shows Windows line breaks", PasteText.ForEditor("a\rb\nc\r\n") == "a\r\nb\r\nc\r\n");
Check("edited text is taken over", PasteText.Confirmed("ls\n", "pwd\r\n") == "pwd\n");
Check("Run still runs after the last break was deleted", PasteText.Confirmed("ls\n", "ls -l") == "ls -l\n");
Check("no break is added if there was none", PasteText.Confirmed("a\nb", "a\r\nb") == "a\nb");
Check("emptied box pastes nothing", PasteText.Confirmed("ls\n", " \r\n") is null);

// --- former name ---
Check("fallback folder gets the former connections",
    File.ReadAllText(Path.Combine(local, "SshTabManager", "connections.json")) == "old");
File.WriteAllText(Path.Combine(local, "SshTabManager", "connections.json"), "newer");
Check("current data wins over the former name",
    File.ReadAllText(AppPaths.Resolve(Path.Combine(dir, "app2"), local).ConnectionsFile) == "newer");
var formerExport = Path.Combine(dir, "former.xml");
File.WriteAllText(formerExport, "<KeyguardSshManager version=\"1\"><Connections><Connection name=\"a\" host=\"h\" user=\"u\"/></Connections></KeyguardSshManager>");
Check("XML export of the former name is still read", ConnectionTransfer.Read(formerExport).Connections.Single().UseKeyguardAgent);

// --- scripts ---
var scriptFile = Path.Combine(dir, "scripts", "scripts.json");
var scriptDialogs = new FakeScriptDialogs();
var web = new FakeTarget("web"); var db = new FakeTarget("db");
FakeTarget? activeTarget = web;
List<IScriptTarget> runningTargets = [web, db];
var scripts = new ScriptsViewModel(new ScriptStore(scriptFile), scriptDialogs, () => activeTarget, () => runningTargets);
Check("starts without scripts", scripts.Items.Count == 0 && !scripts.RunActiveCommand.CanExecute(null));
scriptDialogs.Edit = s => { s.Name = "update"; s.Text = "\r\n  apt update\r\napt list --upgradable\r\n"; };
scripts.AddCommand.Execute(null);
Check("script is added, selected and saved", scripts.Selected?.Name == "update" && new ScriptStore(scriptFile).Load().Scripts.Single().Name == "update");
Check("list shows the first line with content", scripts.Selected!.FirstLine == "apt update");
scripts.RunActiveCommand.Execute(null);
Check("active session only", web.Sent.Single() == "\n  apt update\napt list --upgradable" && db.Sent.Count == 0);
scriptDialogs.Targets = false; scripts.RunSelectedCommand.Execute(null);
Check("cancelled selection sends nothing", web.Sent.Count == 1 && db.Sent.Count == 0);
scriptDialogs.Targets = true; scripts.RunSelectedCommand.Execute(null);
Check("all sessions can be ticked", web.Sent.Count == 2 && db.Sent.Count == 1);
activeTarget = null; scripts.RunActiveCommand.Execute(null);
Check("no active session is reported", web.Sent.Count == 2 && scripts.Status.StartsWith("No running session"));
var before = scripts.Selected;
scriptDialogs.Edit = s => s.Name = "upgrade";
scripts.EditCommand.Execute(null);
Check("edit replaces the entry", !ReferenceEquals(before, scripts.Selected) && scripts.Items.Single().Name == "upgrade");
scriptDialogs.Answer = false; scripts.DeleteCommand.Execute(null);
Check("delete can be cancelled", scripts.Items.Count == 1);
scriptDialogs.Answer = true; scripts.DeleteCommand.Execute(null);
Check("delete removes and saves", scripts.Items.Count == 0 && new ScriptStore(scriptFile).Load().Scripts.Count == 0);
Check("control characters are not sent", ScriptText.Clean("a\u001b[201~\tb\u0003\n\n") == "a[201~\tb");
var longScript = new ScriptItem { Text = string.Join("\n", Enumerable.Range(1, 40)) };
Check("tooltip is shortened", longScript.Preview.EndsWith("10 more line(s)"));
File.WriteAllText(scriptFile, "{ broken");
var damaged = new ScriptStore(scriptFile).Load();
Check("damaged scripts file is kept", damaged.Warning is not null && Directory.GetFiles(Path.GetDirectoryName(scriptFile)!, "scripts.corrupt-*").Length == 1);

// --- placeholders ---
var ph = new ScriptsViewModel(new ScriptStore(Path.Combine(dir, "ph.json")), scriptDialogs, () => web, () => runningTargets);
scriptDialogs.Edit = s => { s.Name = "svc"; s.Text = "echo {{user}}@{{host}}:{{port}} {{name}}\nsystemctl status {{?Service}} {{?Service}}; docker ps --format '{{.Names}}'"; };
ph.AddCommand.Execute(null);
web.Sent.Clear(); db.Sent.Clear();
scriptDialogs.Values = null; ph.RunActiveCommand.Execute(null);
Check("cancelled question sends nothing", web.Sent.Count == 0 && scriptDialogs.Asked.SequenceEqual(["Service"]));
scriptDialogs.Values = new() { ["Service"] = "nginx {{host}}" }; ph.RunSelectedCommand.Execute(null);
Check("values per session, answers not expanded again, other braces kept",
    web.Sent.Single() == "echo root@web.lan:2222 web\nsystemctl status nginx {{host}} nginx {{host}}; docker ps --format '{{.Names}}'"
    && db.Sent.Single().StartsWith("echo root@db.lan:2222 db\n"));
db.Connection.Host = "x;reboot"; ph.RunSelectedCommand.Execute(null);
Check("unsafe connection value stops all sessions", scriptDialogs.Warnings == 1 && web.Sent.Count == 1 && db.Sent.Count == 1);
web.CanRun = false; ph.RunActiveCommand.Execute(null);
Check("session ended meanwhile is reported", web.Sent.Count == 1 && ph.Status.Contains("Nothing was sent"));
web.CanRun = true;

// --- script import and export ---
foreach (var extension in new[] { "json", "xml" })
{
    var exportFile = Path.Combine(dir, "scripts-export." + extension);
    scriptDialogs.Path = exportFile; ph.ExportCommand.Execute(null);
    var read = ScriptTransfer.Read(exportFile).Single();
    Check($"{extension} round trip", read.Name == "svc" && ScriptText.Clean(read.Text) == ph.Items[0].Text);
    ph.ImportCommand.Execute(null);
    Check($"{extension} duplicate is skipped", ph.Items.Count == 1);
}
var other = ScriptTransfer.Merge(ph.Items, [new ScriptItem { Name = "svc", Text = "a\u001bb" }, new ScriptItem { Name = "", Text = "x" }]);
Check("same name gets a number, invalid is counted", other.Added.Single() is { Name: "svc (2)", Text: "ab" } && other.Invalid == 1);
var again = ScriptTransfer.Merge([.. ph.Items, .. other.Added], [new ScriptItem { Name = "svc", Text = "ab" }]);
Check("renamed import is recognised again", again.Added.Count == 0 && again.Duplicates == 1);
scriptDialogs.Path = formerExport; ph.ImportCommand.Execute(null);
Check("a connection export is rejected", scriptDialogs.Warnings == 2 && ph.Items.Count == 1);
File.WriteAllText(Path.Combine(dir, "dtd.xml"), "<!DOCTYPE a [<!ENTITY e \"x\">]><SshTabManagerScripts><Script name=\"a\">&e;</Script></SshTabManagerScripts>");
scriptDialogs.Path = Path.Combine(dir, "dtd.xml"); ph.ImportCommand.Execute(null);
Check("DTD is rejected", scriptDialogs.Warnings == 3 && ph.Items.Count == 1);

// --- choosing targets ---
var prod = new FakeTarget("a"); prod.Connection.Folder = "Servers/Prod";
var deep = new FakeTarget("b"); deep.Connection.Folder = "Servers/Prod/Web";
var test = new FakeTarget("c"); test.Connection.Folder = "Servers/Production-Test";
var selection = new TargetSelection([prod, deep, test]);
Check("nothing is ticked at the start", !selection.HasSelection);
Check("every folder level is offered", selection.Groups.Select(g => g.Path).SequenceEqual(["", "Servers", "Servers/Prod", "Servers/Prod/Web", "Servers/Production-Test"]));
var prodGroup = selection.Groups.Single(g => g.Path == "Servers/Prod");
prodGroup.IsChecked = true;
Check("folder includes subfolders only", selection.Selected.SequenceEqual([prod, deep]) && selection.Groups[0].IsChecked is null);
selection.Sessions[1].IsSelected = false;
Check("folder shows a partial selection", prodGroup.IsChecked is null);
prodGroup.IsChecked = false;
Check("folder can be cleared", !selection.HasSelection);

// --- ask before running ---
var cf = new ScriptsViewModel(new ScriptStore(Path.Combine(dir, "cf.json")), scriptDialogs, () => prod, () => [prod, deep]);
scriptDialogs.Edit = s => { s.Name = "reboot"; s.Text = "echo {{name}}\nreboot"; s.Confirm = true; };
cf.AddCommand.Execute(null);
scriptDialogs.Run = false; cf.RunActiveCommand.Execute(null);
Check("marked script asks and can be cancelled", scriptDialogs.Confirmations == 1 && prod.Sent.Count == 0);
scriptDialogs.Run = true; scriptDialogs.Tick = s => s.Sessions[1].IsSelected = true; cf.RunSelectedCommand.Execute(null);
Check("only the ticked session gets it", prod.Sent.Count == 0 && deep.Sent.Single() == "echo b\nreboot");
Check("preview shows the finished text and target", scriptDialogs.Preview == "── b ──\necho b\nreboot");
Check("flag is saved", new ScriptStore(Path.Combine(dir, "cf.json")).Load().Scripts.Single().Confirm);
foreach (var extension in new[] { "json", "xml" })
{
    var flagged = Path.Combine(dir, "flag." + extension);
    ScriptTransfer.Export(cf.Items, flagged);
    Check($"flag survives {extension}", ScriptTransfer.Merge([], ScriptTransfer.Read(flagged)).Added.Single().Confirm);
}

// --- search ---
var filtered = 0; cf.FilterChanged += () => filtered++;
cf.Search = " REBOOT ";
Check("search finds name and text regardless of case", cf.Matches(cf.Items[0]) && cf.Selected is not null && filtered == 1);
cf.Search = "docker";
Check("hidden script is not selected", cf.Selected is null && !cf.RunActiveCommand.CanExecute(null));
scriptDialogs.Edit = s => { s.Name = "df"; s.Text = "df -h"; };
cf.AddCommand.Execute(null);
Check("new script stays visible", cf.Search == "" && cf.Selected?.Name == "df");

// --- languages ---
Check("system language, otherwise English", Loc.Resolve("system", "de") == "de" && Loc.Resolve("system", "fr") == "en"
    && Loc.Resolve("en", "de") == "en" && Loc.Resolve("de", "en") == "de" && Loc.Resolve("xx", "en") == "en");
static string Holes(string t) => string.Join(",", System.Text.RegularExpressions.Regex.Matches(t, @"\{\d\}").Select(m => m.Value).Order());
var broken = Loc.Texts.Where(t => t.Value.En.Length == 0 || t.Value.De.Length == 0 || Holes(t.Value.En) != Holes(t.Value.De)).Select(t => t.Key).ToList();
Check("every text exists in both languages with the same values " + string.Join(" ", broken), broken.Count == 0);
var sources = new DirectoryInfo(AppContext.BaseDirectory);
while (sources is not null && !File.Exists(Path.Combine(sources.FullName, "SshTabManager.csproj"))) sources = sources.Parent;
var used = Directory.GetFiles(sources!.FullName, "*.*", SearchOption.AllDirectories)
    .Where(f => (f.EndsWith(".cs") || f.EndsWith(".xaml")) && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}tests{Path.DirectorySeparatorChar}"))
    .SelectMany(f => System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(f),
            @"(?:Loc\.T\(|Choice\()""(\w+)""|\{local:T (\w+)\}|Loc\.T\([^;\n]*?\? ""([A-Z]\w+)"" : ""([A-Z]\w+)""")
        .SelectMany(m => m.Groups.Cast<System.Text.RegularExpressions.Group>().Skip(1).Where(g => g.Success).Select(g => g.Value)))
    .Distinct().ToList();
var unknown = used.Where(k => !Loc.Texts.ContainsKey(k)).ToList();
Check($"all {used.Count} referenced keys exist " + string.Join(" ", unknown), used.Count > 80 && unknown.Count == 0);
Loc.Current.Use("de");
Check("placeholders in a text survive formatting", Loc.T("ScriptLabel").Contains("{{host}}") && Loc.T("EndSession", "web {1}") == "Sitzung „web {1}“ beenden?");
var german = new SessionTabs().Open("db", new object()); german.IsRunning = false;
Check("tab header is translated", german.Header == "db (beendet)");
ph.Relocalize();
Loc.Current.Use("en");

// --- settings ---
var settingsFile = Path.Combine(dir, "settings", "settings.json");
var warned = 0; var changes = 0;
var settings = new SettingsViewModel(settingsFile, _ => warned++);
settings.Changed += () => changes++;
Check("defaults follow the system", settings.Language == "system" && settings.IsSystemTheme && !File.Exists(settingsFile));
settings.Language = "de"; settings.IsDark = true;
var reread = new SettingsViewModel(settingsFile, _ => warned++);
Check("every change is saved at once", reread.Language == "de" && reread.Theme == "dark" && changes == 2);
settings.IsDark = false; settings.Language = null!; // what deselecting a control sends
Check("deselecting changes nothing", settings.Theme == "dark" && settings.Language == "de" && changes == 2);
File.WriteAllText(settingsFile, "{ \"Language\": \"xx\", \"Theme\": 5 }");
Check("damaged settings mean defaults", new SettingsViewModel(settingsFile, _ => warned++).Language == "system" && warned == 0);

// --- backup ---
var backupFile = Path.Combine(dir, "backup.json");
var safetyDir = Path.Combine(dir, "backups");
var bDialogs = new FakeDialogs { Edit = c => { c.Name = "one"; c.Host = "h1"; c.User = "u"; } };
var bMain = new MainViewModel(new ConnectionStore(Path.Combine(dir, "b", "connections.json")), bDialogs);
var bScripts = new ScriptsViewModel(new ScriptStore(Path.Combine(dir, "b", "scripts.json")), scriptDialogs, () => null, () => []);
var bSettings = new SettingsViewModel(Path.Combine(dir, "b", "settings.json"), _ => warned++);
var backupDialogs = new FakeBackupDialogs { Path = backupFile };
var backups = new BackupService(bMain, bScripts, bSettings, backupDialogs, safetyDir);
bMain.AddConnectionCommand.Execute(null);
scriptDialogs.Edit = s => { s.Name = "s1"; s.Text = "ls"; s.Confirm = true; };
bScripts.AddCommand.Execute(null);
bSettings.Language = "de";
backups.Create();
var content = BackupService.Read(backupFile);
Check("backup contains everything", content.Connections.Single().Name == "one" && content.Scripts.Single().Confirm && content.Settings!.Language == "de" && content.Folders.Contains("Servers"));

bDialogs.Edit = c => { c.Name = "two"; c.Host = "h2"; c.User = "u"; };
bMain.AddConnectionCommand.Execute(null);
scriptDialogs.Edit = s => { s.Name = "s2"; s.Text = "pwd"; };
bScripts.AddCommand.Execute(null);
bSettings.Language = "en";

backupDialogs.Mode = RestoreMode.Cancel; backups.Restore();
Check("cancel changes nothing", bMain.Data.Connections.Count == 2 && !Directory.Exists(safetyDir));
backupDialogs.Mode = RestoreMode.Add; backups.Restore();
Check("add keeps what is there", bMain.Data.Connections.Count == 2 && bScripts.Items.Count == 2 && bSettings.Language == "en");
backupDialogs.Mode = RestoreMode.Replace; backups.Restore();
Check("replace restores the backup", bMain.Data.Connections.Single().Name == "one" && bScripts.Items.Single().Name == "s1" && bSettings.Language == "de");
Check("replaced state is saved", new ScriptStore(Path.Combine(dir, "b", "scripts.json")).Load().Scripts.Count == 1
    && new ConnectionStore(Path.Combine(dir, "b", "connections.json")).Load().Data.Connections.Count == 1);
var safety = Directory.GetFiles(safetyDir).Single();
Check("previous state was saved first", BackupService.Read(safety) is { Connections.Count: 2, Scripts.Count: 2 });
File.WriteAllText(Path.Combine(dir, "wrong.json"), "{ \"Connections\": [] }");
backupDialogs.Path = Path.Combine(dir, "wrong.json"); backups.Restore();
Check("other files are not restored", backupDialogs.Warnings == 1 && bMain.Data.Connections.Count == 1);
backupDialogs.Path = backupFile;
var noSafety = new BackupService(bMain, bScripts, bSettings, backupDialogs, backupFile); // a file, not a folder
bMain.AddConnectionCommand.Execute(null); noSafety.Restore();
Check("no replace without safety copy", backupDialogs.Warnings == 2 && bMain.Data.Connections.Count == 2);

Directory.Delete(dir, true);
Console.WriteLine($"\n{total - failed}/{total} passed");
return failed == 0 ? 0 : 1;

sealed class FakeDialogs : IDialogService
{
    public Action<ConnectionItem> Edit = _ => { };
    public string? Folder;
    public bool Answer = true;
    public ConnectionItem? Opened;
    public string? Path;
    public string? AskImportPath() => Path;
    public string? AskExportPath() => Path;
    public bool EditConnection(ConnectionItem item, string title) { Edit(item); return true; }
    public string? AskFolderName(string title, string currentName) => Folder;
    public bool Confirm(string message) => Answer;
    public int Warnings;
    public void Warn(string message) => Warnings++;
    public void OpenTerminal(ConnectionItem item) => Opened = item;
}

sealed class FakeScriptDialogs : IScriptDialogs
{
    public Dictionary<string, string>? Values;
    public List<string> Asked = new();
    public string? Path;
    public int Warnings;
    public IReadOnlyDictionary<string, string>? AskValues(string scriptName, IReadOnlyList<string> labels) { Asked = labels.ToList(); return Values; }
    public string? AskScriptImportPath() => Path;
    public string? AskScriptExportPath() => Path;
    public Action<ScriptItem> Edit = _ => { };
    public bool Answer = true;
    public string LastQuestion = "";
    public bool EditScript(ScriptItem item, string title) { Edit(item); return true; }
    public bool Confirm(string message) { LastQuestion = message; return Answer; }
    public Action<TargetSelection> Tick = s => s.Groups[0].IsChecked = true;
    public bool Targets = true, Run = true;
    public string Preview = "";
    public int Confirmations;
    public bool AskTargets(string scriptName, TargetSelection selection) { Tick(selection); return Targets; }
    public bool ConfirmRun(string scriptName, string preview) { Preview = preview; Confirmations++; return Run; }
    public void Warn(string message) => Warnings++;
}

sealed class FakeTarget(string title) : IScriptTarget
{
    public List<string> Sent = new();
    public string Title => title;
    public ConnectionItem Connection { get; set; } = new() { Name = title, Host = title + ".lan", User = "root", Port = 2222 };
    public bool CanRun { get; set; } = true;
    public void Run(string script) => Sent.Add(script);
}

sealed class FakeBackupDialogs : IBackupDialogs
{
    public string? Path;
    public RestoreMode Mode;
    public int Warnings;
    public string? AskBackupSavePath() => Path;
    public string? AskBackupOpenPath() => Path;
    public RestoreMode AskRestoreMode(int connections, int scripts) => Mode;
    public void Warn(string message) => Warnings++;
}
