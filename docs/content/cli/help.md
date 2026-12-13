---
title: 2dog help
description: "List 2dog commands or look up the options for one command."
tagline: "Find a command's options in your terminal."
---

# `2dog help`

Run `dnx 2dog help` to list the commands. Add a command name to see its
arguments and options. For example, `dnx 2dog help add` lists the host
flags you can use in an existing game.

If you installed the tool globally, running `2dog` without arguments also
prints the version.

```bash
2dog help [verb]
```

| Argument | Description |
|----------|-------------|
| `[verb]` | Command name (`new`, `add`, `doctor`, `update`, `pack`, `repl`, `skill`, `version`, `help`) |

## Examples

```bash
dnx 2dog help new
dnx 2dog add --help
```
