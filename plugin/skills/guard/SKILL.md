---
name: guard
description: Turn the chat size guard on, to warn only, or off.
argument-hint: on | warn | off
disable-model-invocation: true
allowed-tools: Bash(tokpal guard *), PowerShell(tokpal guard *)
---

This command is normally answered by the plugin's hook before it reaches you. You are seeing it, so the hook did not run.

The user typed: $ARGUMENTS

If that is exactly `on`, `warn` or `off`, run `tokpal guard` with that word and report the result in one line. If the program is not found, tell the user to install it with the steps in the README. Run nothing else.
