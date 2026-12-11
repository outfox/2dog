---
title: 2dog skill
description: "Reference for 2dog skill: write the REPL working guide where Claude Code, Codex and other coding agents read project instructions."
tagline: "Learn how to teach your coding agent to work with a live Godot game."
---

# `2dog skill`

Writes the REPL working guide for coding agents (covering [`2dog repl exec`](/cli/repl), globals, `$` paths, engine-thread timing, per-frame handlers, and multi-agent sessions). Re-run after updating `2dog` to refresh; unchanged files are not rewritten. `2dog new --repl` and `2dog add --repl` write the Claude skill automatically, and `:help agents` prints the same text inside a REPL.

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
