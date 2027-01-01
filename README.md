<p align="center">
  <img src="docs/logo.png" alt="SSH TabManager" width="420">
</p>

# SSH TabManager (0.21)

Source: [STECL1980/SshTabManager](https://github.com/STECL1980/SshTabManager/)

WPF connection manager that runs Windows OpenSSH in a ConPTY and renders it with xterm.js in WebView2.
Keyguard remains the key holder; no passwords or private keys are stored.

## Requirements
- Windows 10 1903+ / Windows 11
- Visual Studio 2026 / .NET 10 SDK
- Windows OpenSSH Client, WebView2 Runtime
- Keyguard with its SSH agent enabled

## Build, test, run
```powershell
dotnet run --project .\tests\SshTabManager.Tests
dotnet run --project .\SshTabManager.csproj
```

## Layout
- `Core/`: logic without WPF dependency (view model, storage, ssh arguments)
- `ConPtySession.cs`: pseudo console host
- `Web/`: terminal page, xterm.js 6.0.0 and fit addon 0.11.0 (MIT, see `xterm.LICENSE.txt`)

## Sessions and shortcuts
Each connection opens in a tab of the main window.
Ctrl+Tab / Ctrl+Shift+Tab: switch tabs, Ctrl+Shift+W: close tab, Ctrl+Shift+B: show/hide connections, Ctrl+Shift+S: show/hide scripts.

## Scripts
The "Scripts" button above the tabs opens a list (name and first line; hover to see the script).
Double-click or "Edit" opens a plain text editor. "Run in active session" sends the script to the visible tab;
"Run in selected sessions" opens a list where you tick single sessions, a connection folder (including its
subfolders) or all of them; nothing is ticked at the start.
The search box filters by name and script text.
- "Ask before running" (in the editor) shows the finished text and the target sessions before this script is sent.
  The application does not detect dangerous commands by itself.
- Placeholders: `{{host}}`, `{{user}}`, `{{port}}`, `{{name}}` are taken from the connection of each session.
  `{{?Label}}` is asked before the run (same answer for all sessions) and inserted exactly as typed, so quote it
  in the script if it may contain spaces. Other braces such as `{{.Names}}` stay unchanged.
  If a connection value contains characters the shell would interpret, nothing is sent.
- Import and export (JSON or XML) are in the settings. Import only adds; a different script with
  a known name gets a number. Read imported scripts before running them.
- The script is typed into the shell and confirmed with Enter. It is not copied to the server as a file.
- Do not run a script while a session waits for a password or a question: it would be taken as the answer.
- In full screen programs (tmux) it is only inserted; if the program does not support bracketed paste (some editors and pagers), nothing is sent.
- Scripts are stored as plain text in `data\scripts.json`. Do not put passwords or tokens into them.

## Clipboard
- Selecting with the mouse copies; right click or Ctrl+V pastes. Ctrl+C copies if something is selected.
- Text ending with a line break is shown in an editable box and run after confirmation; without one it stays editable on the command line.
  In full screen programs (vim, nano, tmux) it is only pasted.
- Programs that capture the mouse (vim, tmux) receive right click; use Shift+right click to paste.
- Control characters other than tab and line breaks are removed from pasted text.
- OSC 52: programs on the server may set (never read) the clipboard, only from the visible tab.
  Whether the sequence passes ConPTY depends on the Windows version.

## Settings
The gear button opens the settings. Every change takes effect and is saved at once (`data\settings.json`).
- Language: system language (German, otherwise English), Deutsch or English. Messages from `ssh` and the server stay as they are.
- Color scheme: light, dark or follow Windows (WPF Fluent `ThemeMode`). The terminal is always dark.
- Import and export of connections and of scripts, and the full backup.

## Backup
"Create backup" writes connections, folders, scripts and settings into one JSON file (not encrypted).
"Restore" either adds what is missing or replaces everything; before replacing, the current state is saved
to `data\backups`.

## Folders
Folders can be nested (stored as paths such as `Servers/Production`). Right-click for new, rename and delete.
Import and export are in the settings.
Drag connections and folders to move them; drop a folder on empty space to move it to the top level.
`Servers` is the default folder and cannot be renamed, moved or deleted.

## Import and export
JSON or XML, chosen by file extension. Import only adds entries and skips exact duplicates.
Extra OpenSSH options from a file are kept only after confirmation, because they can run programs.

## Portable single file
```cmd
publish.cmd
```
Result: `publish\win-x64\SshTabManager.exe` (includes the .NET runtime; copy just this file).
Needed on the target PC: Windows 10/11 x64, WebView2 Runtime, Windows OpenSSH Client, Keyguard.
Native libraries are unpacked to `%TEMP%\.net` at start.

## Upgrading from Keyguard SSH Manager
Up to 0.15 the application had that name. To keep portable data, copy the old `data` folder next to
`SshTabManager.exe` before the first start. Data in `%LOCALAPPDATA%` and old XML/JSON exports are taken over.

## Data
`data\connections.json` next to the exe (previous version: `.bak`). Connections from earlier versions
in `%LOCALAPPDATA%\SshTabManager` are copied once. If the program folder is not writable,
`%LOCALAPPDATA%` is used and a warning is shown.

The default agent pipe is `//./pipe/keyguard-ssh-agent`.

## Use of AI
This project is developed with AI assistance (Claude by Anthropic). Since version 0.3, large parts of the
code, the tests and this documentation were generated by the AI from the maintainer's requirements.

- The logic in `Core/` is covered by automated tests (`tests/`).
- The AI had no Windows environment: it could not build or run the WPF user interface, ConPTY or the
  single-file publish. These need to be checked manually on Windows.
- The code has not had an independent security audit. Review it before using it with important systems.
