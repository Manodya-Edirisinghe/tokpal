# Tokpal

<img src="docs/cover.jpg" width="420" alt="Little Tokpal holds up one short handoff note beside a big terminal character struggling under a pile of chat messages">

A Claude Code plugin that keeps chats small, because every step in a chat re-reads the whole chat.

Everything runs on your computer. There is no network access, telemetry or account. This project is not affiliated with Anthropic.

**New here?** Watch the [short video](docs/tokpal.mp4). For the full step-by-step guide, open `docs/index.html` in your browser after you clone this repository.

## Install

You need the .NET SDK 8 or newer, and Claude Code.

1. Clone this repository and install the program:

   ```
   git clone https://github.com/Manodya-Edirisinghe/tokpal.git
   cd tokpal
   dotnet pack src/Tokpal -c Release -o artifacts
   dotnet tool install --global Tokpal --add-source artifacts
   ```

2. Open a new terminal in this folder and add the plugin. Keep the folder, because the plugin is linked to it:

   ```
   claude plugin marketplace add ./
   claude plugin install tokpal@tokpal
   ```

3. Restart Claude Code (in VS Code, reload the window), then run `/tokpal:setup` to review the recommended defaults. Nothing changes until you accept.

4. Optional, for the chat size in the VS Code status bar (needs Node.js):

   ```
   cd vscode
   npm run package
   code --install-extension ../artifacts/tokpal-vscode.vsix
   ```

### Update

Get the new version of this folder, run these in it, then restart Claude Code. Repeat step 4 if you use the VS Code extension.

```
dotnet pack src/Tokpal -c Release -o artifacts
dotnet tool update --global Tokpal --add-source artifacts
claude plugin marketplace update tokpal
claude plugin update tokpal@tokpal
```

If hooks report that `tokpal` is not found, add the .NET tools folder to your PATH (`%USERPROFILE%\.dotnet\tools` on Windows, `~/.dotnet/tools` on Mac and Linux).

## Use

| Command in Claude Code | What it does |
|---|---|
| `/tokpal:handoff` | Saves a short note about the task. Run `/clear` next, and the new chat loads it. |
| `/tokpal:guard on` | Warns at 100k tokens and blocks at 200k. This is the default. |
| `/tokpal:guard warn` | Warns only. |
| `/tokpal:guard off` | No warnings or blocks. |
| `/tokpal:quick <task>` | Does one small task with low effort. Your normal effort returns afterwards. |
| `/tokpal:deep <task>` | Does one hard task with high effort. Your normal effort returns afterwards. |
| `/tokpal:setup` | Compares your settings with the recommended ones and applies what you choose. |

If a prompt is blocked and you need that chat, send it again with `--go` at the end. `/guard` uses no tokens. `/handoff` and `/setup` use some, because Claude does the work.

The plugin also adds two agents that work in their own context on cheaper models. Claude picks them when they fit, or you can ask for them by name:

- `tokpal:search` (Haiku) looks through many files and returns only the answer. It can't change files.
- `tokpal:builder` (Sonnet) makes routine changes that are already decided.

In a terminal you can also run:

```
tokpal pet off                 hide the pet
tokpal trim off                don't shorten build output
tokpal limits 120000 250000    change the warning and block limits
tokpal guard                   show the current mode
```

### Change the limits

Tokpal warns at 100,000 tokens and blocks at 200,000. To change that, give the warning limit first, then the block limit.

**In a terminal:** run this in any normal terminal, not in the Claude Code prompt:

```
tokpal limits 300000 400000
```

**In VS Code** (needs the extension from step 4 of the install):

1. Click the chat size in the status bar, at the bottom right.
2. Choose **Change limits...**.
3. Type both numbers with a space between them, for example `300000 400000`, and press Enter.

Both ways change the same setting. It applies to all your chats from your next prompt, with no restart. The warning limit must be lower than the block limit. To go back to the defaults, use `100000 200000`.

These limits don't change how much Claude can hold. If your model's context window is smaller than your block limit, Claude Code may compact the chat first. Run `/context` in Claude Code to see your maximum.

## Good to know

- A note loads once, in the next new chat in the same project, within 12 hours.
- The chat size comes from Claude Code's local transcript. That format is internal and may change. If it can't be read, the guard stays silent and never blocks you.
- The status line is CLI only. In VS Code, use the extension in `vscode/`. It follows the most recently active chat in the open folder.
- Output of `dotnet`, `npm`, `npx` and `ng` build, test and install commands is shortened when it is over 6,000 characters. Errors and warnings are kept (up to 60 different ones), and the full text is saved in `~/.tokpal/outputs`. Commands that fail, or that also print something else, are never shortened.

## Security and privacy

- Only token counts are read from transcripts. Prompts and replies are not stored.
- Data is in `~/.tokpal`: your choices, small session records (project path, transcript path and last warning), handoff notes and the full text of shortened build output. Session records are deleted after 14 days, notes after 30 and build output after 2.
- Handoff notes are scanned for common secret formats, which are removed. The scan can't catch everything, so don't put secrets in chats.
- `/tokpal:setup` backs up your settings file before changing it.
- At the start of each chat the program compares the plugin files with its built-in copy and warns if they differ.
- The optional `protect` setting stops Claude's edit tools from changing the plugin or guard settings. These checks catch accidents. They can't stop someone who controls the computer.

## Uninstall

Run `/plugin uninstall tokpal@tokpal` in Claude Code, then `dotnet tool uninstall --global Tokpal`, and `code --uninstall-extension tokpal.tokpal` if you added the extension. Delete `~/.tokpal` to remove its data. If you applied the recommended settings, undo them in `~/.claude/settings.json` (backups are in `~/.tokpal/backups`), and remove `statusLine` if it uses Tokpal.

## Develop

`dotnet test tests/Tokpal.Tests`, `node vscode/test.js <path to tokpal>`, then `claude plugin validate plugin --strict`. When you release, change the version in `Tokpal.csproj`, `plugin/.claude-plugin/plugin.json` and `vscode/package.json`.

## Licence

[MIT](LICENSE)
