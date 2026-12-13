---
title: 2dog skill
description: "Reference for 2dog skill: write the REPL working guide where Claude Code, Codex and other coding agents read project instructions."
tagline: "Learn how to teach your coding agent to work with a live Godot game."
---

# `2dog skill`

To give a coding agent instructions for working with a running game,
run `dnx 2dog skill --codex` for Codex or `dnx 2dog skill` for Claude Code.
To read the guide yourself, enter `:help agents` at the REPL prompt.

The guide covers [running code](/cli/repl), selecting nodes, timing work
between frames and sharing a host across agent sessions.

`2dog new --repl` and `2dog add --repl` already write the Claude skill.
Run the command again after updating the tool to refresh the guide.
Unchanged files stay untouched.

## Command syntax

```bash
2dog skill [path] [options]
```

| Argument | Description |
|----------|-------------|
| `[path]` | Project directory; defaults to the current directory |

## Options

| Option | Description |
|--------|-------------|
| `--claude` | Write `.claude/skills/2dog-repl/SKILL.md` for Claude Code (default) |
| `--codex` | Write the guide between `<!-- 2dog:repl-guide -->` markers in `AGENTS.md` |
| `--dry-run` | Print the plan; change nothing |

Also accepts the [global and output options](/dnx-2dog#global-options).

## Examples

```bash
dnx 2dog skill                              # .claude/skills/2dog-repl/SKILL.md
dnx 2dog skill --codex                      # marked section in AGENTS.md
dnx 2dog skill --claude --codex             # both
dnx 2dog skill path/to/MyGame --dry-run
```
