---
title: 2dog skill
description: "Install the 2dog project guide, the live REPL guide or both for Claude Code and Codex."
tagline: "Choose what your coding agent needs for your project or a live Godot session."
---

# `2dog skill`

Run `dnx 2dog skill --set all --codex` next to `project.godot` to add
both guides to `AGENTS.md`. The default command, `dnx 2dog skill`, still
installs just the REPL guide for Claude Code.

## Choose a skill set

| `--set` value | When to use it |
|---------------|----------------|
| `2dog` | Create or extend a game project, build and test hosts, diagnose problems and align package versions |
| `2dog-repl` | Share a running editor or game, compare scenes, send input to a window, capture frames and hot reload changes (default) |
| `all` | Install both skills |

`2dog new --repl` and `2dog add --repl` already write the Claude
`2dog-repl` skill. To read its guide without writing files, type
`:help agents` at the [REPL prompt](/hosts/repl).

Rerun the command after updating the tool to refresh the selected skills.
Codex guides use separate `general-guide` and `repl-guide` sections in
`AGENTS.md`. Keep your own instructions outside the marked sections.
Updating one guide preserves the other. Unchanged files stay untouched.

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
| `--set <name>` | Choose `2dog`, `2dog-repl` (default) or `all` |
| `--claude` | Write `.claude/skills/<name>/SKILL.md` for each selected skill (default) |
| `--codex` | Write a marked section per selected skill in `AGENTS.md` |
| `--dry-run` | Print the plan; change nothing |

Also accepts the [global and output options](/dnx-2dog#global-options).

## Examples

```bash
dnx 2dog skill --set 2dog                       # project skill for Claude Code
dnx 2dog skill --set 2dog-repl --codex          # live REPL guide in AGENTS.md
dnx 2dog skill --set all --claude --codex       # both skills for both agents
dnx 2dog skill path/to/MyGame --set all --dry-run
```
