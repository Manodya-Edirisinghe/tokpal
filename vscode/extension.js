'use strict';
const vscode = require('vscode');
const { execFile } = require('child_process');
const fs = require('fs');
const os = require('os');
const path = require('path');

const POLL_MS = 3000;

function program() {
  const name = process.platform === 'win32' ? 'tokpal.exe' : 'tokpal';
  const installed = path.join(os.homedir(), '.dotnet', 'tools', name);
  return process.env.TOKPAL_EXE || (fs.existsSync(installed) ? installed : name);
}

/** Runs Tokpal without a shell, and never from the open folder, so a project can't supply its own copy. */
function run(args) {
  return new Promise((resolve, reject) =>
    execFile(program(), args, { cwd: os.homedir(), timeout: 10000, windowsHide: true, encoding: 'utf8' }, (error, stdout, stderr) =>
      error ? reject(new Error(stderr.trim() || error.message)) : resolve(stdout.trim())));
}

const folders = () => (vscode.workspace.workspaceFolders || []).filter(f => f.uri.scheme === 'file').map(f => f.uri.fsPath);

function stamp(paths) {
  return paths.map(p => { try { const s = fs.statSync(p); return `${s.mtimeMs}:${s.size}`; } catch { return '-'; } }).join('|');
}

function activate(context) {
  const item = vscode.window.createStatusBarItem('tokpal.size', vscode.StatusBarAlignment.Right, 100);
  item.name = 'Tokpal';
  item.command = 'tokpal.menu';

  let status = null, last = null, busy = false, again = false, failures = 0;

  async function refresh() {
    if (busy) { again = true; return; }
    busy = true;
    try {
      // Taken before reading, so a change made during the read is picked up next time.
      const before = status && stamp(status.watch);
      const next = JSON.parse(await run(['status', ...folders()]));
      last = status && String(status.watch) === String(next.watch) ? before : null;
      status = next;
      show(item, status);
    } catch (error) {
      status = null;
      last = null;
      problem(item, error);
    } finally {
      busy = false;
      if (again) { again = false; refresh(); }
    }
  }

  const timer = setInterval(() => {
    if (folders().length === 0) return item.hide();
    // After an error, try again about every 30 seconds instead of every 3.
    if (!status) { if (++failures % 10 === 0) refresh(); return; }
    if (stamp(status.watch) !== last) refresh();
  }, POLL_MS);

  context.subscriptions.push(item, { dispose: () => clearInterval(timer) },
    vscode.workspace.onDidChangeWorkspaceFolders(refresh),
    vscode.commands.registerCommand('tokpal.menu', () => menu(status, refresh)));
  if (folders().length > 0) refresh();
}

function show(item, s) {
  item.text = s.found ? `${s.text} tokens` : `${s.pet ? '(•ᴗ•) ' : ''}no chat yet`;
  const color = !s.found || s.guard === 'off' ? null : ['', 'warningBackground', 'errorBackground'][s.level];
  item.backgroundColor = color ? new vscode.ThemeColor(`statusBarItem.${color}`) : undefined;
  item.tooltip = [
    s.found ? `Claude chat: ${s.tokens.toLocaleString('en-US')} tokens${s.pet ? `, ${s.mood}` : ''}` : 'No Claude chat with a message in this folder yet',
    `Guard ${s.guard}: warns at ${s.warnAt / 1000}k, blocks at ${s.blockAt / 1000}k`,
    s.level > 0 ? 'Run /tokpal:handoff, then /clear, to continue in a small chat' : 'Click for options',
  ].join('\n');
  item.show();
}

function problem(item, error) {
  item.text = '$(warning) Tokpal';
  item.backgroundColor = undefined;
  item.tooltip = `The tokpal program did not answer. Install or update it to version 3 or newer.\n${error.message}`;
  item.show();
}

async function menu(s, refresh) {
  if (!s) {
    vscode.window.showWarningMessage('Tokpal did not answer. Install or update the program to version 3 or newer, then reload the window.');
    return;
  }
  const mark = on => (on ? '$(check) ' : '$(blank) ');
  const pick = await vscode.window.showQuickPick([
    { label: `${mark(s.guard === 'on')}Guard on`, description: 'warn, then block', args: ['guard', 'on'] },
    { label: `${mark(s.guard === 'warn')}Guard warns only`, description: 'never block', args: ['guard', 'warn'] },
    { label: `${mark(s.guard === 'off')}Guard off`, args: ['guard', 'off'] },
    { label: `${mark(s.pet)}Pet`, description: s.pet ? 'select to hide' : 'select to show', args: ['pet', s.pet ? 'off' : 'on'] },
    { label: `${mark(s.trim)}Shorten build output`, description: s.trim ? 'select to turn off' : 'select to turn on', args: ['trim', s.trim ? 'off' : 'on'] },
    { label: '$(blank) Change limits...', description: `${s.warnAt} and ${s.blockAt} tokens`, limits: true },
  ], { title: 'Tokpal', placeHolder: 'These settings apply to all your Claude Code chats' });
  if (!pick) return;

  let args = pick.args;
  if (pick.limits) {
    const text = await vscode.window.showInputBox({
      title: 'Warning and block limits, in tokens', value: `${s.warnAt} ${s.blockAt}`,
      validateInput: v => (/^\s*\d+\s+\d+\s*$/.test(v) ? null : 'Enter two whole numbers, for example: 100000 200000'),
    });
    if (!text) return;
    args = ['limits', ...text.trim().split(/\s+/)];
  }
  try {
    vscode.window.setStatusBarMessage(await run(args), 5000);
  } catch (error) {
    vscode.window.showErrorMessage(`Tokpal: ${error.message}`);
  }
  refresh();
}

module.exports = { activate, deactivate() {} };
