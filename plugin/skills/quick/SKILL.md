---
name: quick
description: Do one small task with low effort, to use fewer tokens.
argument-hint: <small task>
disable-model-invocation: true
effort: low
---

Do this small task in the fewest steps that still get it right:

$ARGUMENTS

Read only what you need and keep the answer short. If the task turns out to be bigger or riskier than it looked, stop and say so in one or two lines, and suggest `/tokpal:deep`. If no task is given above, ask for it.
