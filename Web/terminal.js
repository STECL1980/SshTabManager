'use strict';
const host = window.chrome.webview;
const term = new Terminal({
  cursorBlink: true,
  scrollback: 5000,
  fontFamily: '"Cascadia Mono", Consolas, monospace',
  fontSize: 14,
  rightClickSelectsWord: false,
  theme: { background: '#0B1118', foreground: '#DCE6F2', cursor: '#DCE6F2' } // always dark
});

const fit = new FitAddon.FitAddon();
const element = document.getElementById('terminal');
term.loadAddon(fit);
term.open(element);
fit.fit();

term.onData(data => host.postMessage({ type: 'input', data }));
term.onResize(({ cols, rows }) => host.postMessage({ type: 'resize', cols, rows }));

term.attachCustomKeyEventHandler(e => {
  const key = e.key.toLowerCase();
  if (e.ctrlKey && !e.altKey) {
    const shortcut = key === 'tab' ? (e.shiftKey ? 'previousTab' : 'nextTab')
      : e.shiftKey && key === 'w' ? 'closeTab'
      : e.shiftKey && key === 'b' ? 'toggleSidebar'
      : e.shiftKey && key === 's' ? 'toggleScripts'
      : null;
    if (shortcut) {
      e.preventDefault();
      if (e.type === 'keydown') host.postMessage({ type: 'shortcut', name: shortcut });
      return false;
    }
  }
  // Paste and copy go through the application, like right click and select.
  const pasteKey = (e.ctrlKey && !e.altKey && key === 'v') || (e.shiftKey && key === 'insert');
  if (pasteKey || (e.ctrlKey && !e.altKey && key === 'c' && term.hasSelection())) {
    e.preventDefault(); // otherwise the browser would paste a second time
    if (e.type === 'keydown') {
      if (pasteKey) requestPaste();
      else {
        copySelection();
        term.clearSelection(); // the next Ctrl+C interrupts again
      }
    }
    return false;
  }
  return true;
});

// --- Clipboard: the application reads and writes it, so the page needs no permission. ---
function copy(text) {
  if (text) host.postMessage({ type: 'copy', text });
}
function copySelection() {
  copy(term.getSelection());
}
function requestPaste() {
  host.postMessage({ type: 'paste' });
}
// With bracketed paste the shell only collects the text and waits for Enter. A trailing line
// break means "run it". Full screen programs (vim, nano) are left alone.
function submitsAfterPaste(text) {
  return term.modes.bracketedPasteMode && term.buffer.active.type === 'normal' && /[\r\n]$/.test(text);
}

// A script was chosen in the application: send it and press Enter. A full screen program (vim,
// less) would take the lines as commands of its own, so there it is at most inserted.
function runScript(script) {
  const text = script.replace(controlCharacters, '').replace(/[\r\n]+$/, '');
  if (!text) return;
  if (term.buffer.active.type === 'normal') {
    term.paste(text);
    term.input('\r');
  } else if (term.modes.bracketedPasteMode) {
    term.paste(text); // tmux and friends: the user presses Enter after a look
    host.postMessage({ type: 'script', result: 'inserted' });
  } else {
    host.postMessage({ type: 'script', result: 'skipped' });
  }
  term.scrollToBottom();
}

// Copy on select: once, when the mouse button is released (also outside the terminal).
// xterm.js attaches its own mouseup handler during mousedown, so it runs after ours
// and finishes the selection there. Hence the check is deferred by one task.
let selecting = false;
element.addEventListener('mousedown', e => { if (e.button === 0) selecting = true; }, true);
document.addEventListener('mouseup', e => {
  if (e.button !== 0 || !selecting) return;
  selecting = false;
  setTimeout(() => { if (term.hasSelection()) copySelection(); }, 0);
});

// Right click pastes. Programs that use the mouse (vim, tmux) keep it; Shift overrides that.
element.addEventListener('contextmenu', e => {
  e.preventDefault();
  if (term.modes.mouseTrackingMode === 'none' || e.shiftKey) requestPaste();
});

// OSC 52 lets programs on the server set the clipboard. Reading it ("?") is never answered.
term.parser.registerOscHandler(52, data => {
  const payload = data.slice(data.indexOf(';') + 1);
  if (data.includes(';') && payload !== '?' && payload.length <= 1000000) {
    try {
      const bytes = Uint8Array.from(atob(payload), c => c.charCodeAt(0));
      host.postMessage({ type: 'copy', text: new TextDecoder().decode(bytes), remote: true });
    } catch { /* not valid base64 */ }
  }
  return true;
});

const controlCharacters = /[\x00-\x08\x0B\x0C\x0E-\x1F\x7F-\x9F]/g;

host.addEventListener('message', ({ data: message }) => {
  switch (message.type) {
    case 'output': {
      const bytes = Uint8Array.from(atob(message.data), c => c.charCodeAt(0));
      // xterm decodes UTF-8 itself, also across chunk borders.
      term.write(bytes, () => host.postMessage({ type: 'ack' }));
      break;
    }
    case 'notice':
      term.write('\r\n' + message.text + '\r\n');
      break;
    case 'paste': {
      // xterm.js passes control characters on. ESC[201~ would end the bracketed paste early
      // and run the rest without asking, so only tab and line breaks are kept.
      const text = message.text.replace(controlCharacters, '');
      const removed = message.text.length - text.length;
      // Ask whenever pasting will run something.
      const runs = submitsAfterPaste(text) || (!term.modes.bracketedPasteMode && /[\r\n]/.test(text));
      if (runs) host.postMessage({ type: 'confirmPaste', text, removed });
      else term.paste(text);
      break;
    }
    case 'pasteConfirmed':
      message.text = message.text.replace(controlCharacters, '');
      if (submitsAfterPaste(message.text)) {
        term.paste(message.text.replace(/[\r\n]+$/, ''));
        term.input('\r'); // Enter, outside of the paste brackets
      } else {
        term.paste(message.text);
      }
      term.focus();
      break;
    case 'run':
      runScript(message.text);
      break;
    case 'focus':
      term.focus();
      break;
    case 'clear':
      term.clear();
      break;
  }
});

new ResizeObserver(() => fit.fit()).observe(element);
host.postMessage({ type: 'ready', cols: term.cols, rows: term.rows });
term.focus();
