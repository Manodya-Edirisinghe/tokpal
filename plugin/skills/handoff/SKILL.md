---
name: handoff
description: Save a short note about the current task so it can continue in a fresh, small chat.
disable-model-invocation: true
allowed-tools: Edit(~/.tokpal/handoffs/**), Bash(tokpal handoff *), PowerShell(tokpal handoff *)
---

Write a handoff note to this new file with the Write tool:

!`tokpal handoff path ${CLAUDE_SESSION_ID}`

Extra focus from the user, if any: $ARGUMENTS

Use only what is already in this conversation. Do not read files or run other commands to prepare it. Keep it under 400 words, with these headings:

- **Goal**: what the user wants
- **Decided**: choices made, with the reason when it matters
- **Changed**: files changed, one line each
- **State**: what works, what fails, what has not been checked
- **Next**: the next steps, in order

Record only what the user actually said. Do not describe anything as approved unless the user approved it.

Never include passwords, keys, tokens, connection strings or customer data. Name where such a value is stored instead.

Then run `tokpal handoff check "<the file path>"` and fix the note if it reports a problem.

Finish with one line: the handoff is saved, and the user can now run `/clear` to continue in a fresh chat.
