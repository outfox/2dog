---
title: 2dog help
description: "List 2dog commands or look up the options for one command."
tagline: "Find a command's options in your terminal."
---

# `2dog help`

Run `dnx 2dog help` to list the commands. Add a command name to see its
arguments and options. For example, `dnx 2dog help add` lists the host
flags you can use in an existing game.

Run `dnx 2dog` to pick a command interactively. When redirected, the
same command prints the version and a short list of commands.

```bash
2dog help [verb]
```

| Argument | Description |
|----------|-------------|
| `[verb]` | Command name (`new`, `add`, `configure`, `doctor`, `update`, `pack`, `repl`, `skill`, `version`, `help`) |

## Examples

```bash
dnx 2dog help new
dnx 2dog add --help
```
