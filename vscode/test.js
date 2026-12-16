'use strict';
// Runs the extension in Node with a stand-in for the VS Code API and the real tokpal program.
// Usage: node test.js [path to tokpal]. It uses a temporary data folder, not your own settings.
const assert = require('assert');
const fs = require('fs');
const os = require('os');
const path = require('path');
const Module = require('module');
const { execFileSync } = require('child_process');

const temp = fs.mkdtempSync(path.join(os.tmpdir(), 'tokpal-vscode-'));
process.env.TOKPAL_HOME = path.join(temp, 'home');
if (process.argv[2]) process.env.TOKPAL_EXE = path.resolve(process.argv[2]);
const exe = process.env.TOKPAL_EXE || 'tokpal';
const project = path.join(temp, 'project');
const transcript = path.join(temp, 'chat.jsonl');

const item = { show() { this.visible = true; }, hide() { this.visible = false; }, dispose() {} };
const commands = {}, messages = [];
let choose = () => undefined, typed;
const vscode = {
  StatusBarAlignment: { Right: 2 },
  ThemeColor: class { constructor(id) { this.id = id; } },
  window: {
    createStatusBarItem: () => item,
    showQuickPick: async items => choose(items),
    showInputBox: async options => { assert.strictEqual(options.validateInput(typed), null); return typed; },
    setStatusBarMessage: m => messages.push(m),
    showErrorMessage: m => messages.push(m),
    showWarningMessage: m => messages.push(m),
  },
  workspace: { workspaceFolders: [{ uri: { scheme: 'file', fsPath: project } }], onDidChangeWorkspaceFolders: () => ({ dispose() {} }) },
  commands: { registerCommand: (id, fn) => { commands[id] = fn; return { dispose() {} }; } },
};
const load = Module._load;
Module._load = (name, ...rest) => (name === 'vscode' ? vscode : load(name, ...rest));

const until = async (check, what) => {
  for (let i = 0; i < 60; i++) { if (check()) return; await new Promise(r => setTimeout(r, 250)); }
  throw new Error(`Timed out: ${what}. The status bar shows: ${item.text}`);
};
const say = tokens => fs.appendFileSync(transcript, JSON.stringify({ type: 'assistant', message: { usage: { input_tokens: tokens } } }) + '\n');
const color = () => item.backgroundColor && item.backgroundColor.id;
const select = async text => { choose = items => items.find(i => i.label.includes(text)); await commands['tokpal.menu'](); };

(async () => {
  const context = { subscriptions: [] };
  require('./extension.js').activate(context);
  try {
    await until(() => item.text === '(•ᴗ•) no chat yet', 'the empty state');

    say(42000);
    execFileSync(exe, ['hook', 'prompt'], { input: JSON.stringify({ session_id: 'a', prompt: 'x', cwd: project, transcript_path: transcript }) });
    await until(() => item.text === '(•ᴗ•) 42k tokens', 'a new chat');
    assert.strictEqual(color(), undefined);

    say(120000);
    await until(() => item.text === '(>_<) 120k tokens', 'the count follows the chat');
    assert.strictEqual(color(), 'statusBarItem.warningBackground');

    say(230000);
    await until(() => item.text === '(x_x) 230k tokens', 'the block level');
    assert.strictEqual(color(), 'statusBarItem.errorBackground');

    await select('Pet');
    await until(() => item.text === '230k tokens', 'hiding the pet');
    await select('Guard off');
    await until(() => color() === undefined, 'no color when the guard is off');
    typed = '300000 400000';
    await select('Change limits');
    await until(() => item.tooltip.includes('warns at 300k'), 'new limits');
    typed = '5 4';
    await select('Change limits');
    assert(messages.at(-1).includes('below the block limit'));

    process.env.TOKPAL_EXE = path.join(temp, 'missing');
    say(10);
    await until(() => item.text === '$(warning) Tokpal', 'a missing program');
    console.log('PASS');
  } catch (error) {
    console.error('FAIL', error.message);
    process.exitCode = 1;
  } finally {
    context.subscriptions.forEach(s => s.dispose());
    fs.rmSync(temp, { recursive: true, force: true });
  }
})();
