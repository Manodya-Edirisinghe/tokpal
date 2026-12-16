---
name: setup
description: Review the recommended token saving defaults and apply the ones you choose.
disable-model-invocation: true
allowed-tools: Bash(tokpal setup show), PowerShell(tokpal setup show)
---

Current and recommended settings:

!`tokpal setup show`

Show the user this comparison briefly, leaving out items that already match. Then ask whether to apply all, choose items, or keep their settings. Use the AskUserQuestion tool if you have it. Change nothing without an answer.

For the items they accept, run `tokpal setup apply <items>`, with the item names separated by spaces, and report its output, including the backup path. Do not edit the settings file yourself.

Finally, mention that `/skills` and `/mcp` let them turn off skills and servers they don't use, which also makes every chat smaller.
