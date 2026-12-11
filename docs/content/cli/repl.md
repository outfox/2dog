---
title: 2dog repl
description: "Reference for 2dog repl: attach to a running REPL host or execute C# and node commands from scripts and agents."
tagline: "Learn how to drive a running game with C# from scripts and coding agents."
---

# `2dog repl`

Connects to a running [REPL host](/hosts/repl) from a terminal, script, or coding agent. See [C# REPL](/hosts/repl) for REPL syntax, globals, modes, and scratch worlds.

```bash
2dog repl [--pipe <name>]                         # attach this terminal
2dog repl exec [code] [options]                   # run code and exit
2dog repl sessions [--pipe <name>]                # list named sessions
2dog repl close <session> [--pipe <name>]         # cancel work and close worlds
```

| Argument | Description |
|----------|-------------|
| `[code]` | C# or REPL commands to execute; omit or pass `-` to read from stdin |
| `<session>` | Name of the session to close |

## Options

| Option | Description |
|--------|-------------|
| `-s, --session <name>` | Persist variables, imports, mode, selected node, and worlds across calls until closed or host stops (otherwise each call uses a fresh session) |
| `--timeout <seconds>` | Cancel after this duration including queue time; preserves the session |
| `--strict` | Fail if a submission logs a Godot error or warning |
| `--pipe <name>` | Select a host by its `--repl-listen` pipe name |
| `--json` | Structured output with per-submission `results`, top-level `errors`, logs, and node `tree` (`name`, `type`, `children`, `hidden`) |

Also accepts the [global and output options](/dnx-2dog#global-options) (`--json` applies to `exec`, `sessions`, and `close`, not interactive attach).

## Finding the host

Terminal-launched hosts listen automatically. For scripts and agents, pass `--repl-listen` so the host stays running when stdin closes:

```bash
dotnet run --project MyGame.repl -- --headless --repl-listen mygame
```

`2dog repl` picks the host for the current project, or the sole running host; pass `--pipe <name>` when multiple hosts qualify. See [local connections](/configuration/repl#local-connections) for host options.

## Execution, sessions, and exit codes

Consecutive C# statements compile and run as one submission with no frames between them; a line without a trailing semicolon ends the submission and prints its value. Shell and `:` commands run separately, `#load "file.csx"` runs as one submission, and `:exit` ends the request without closing a named session. If a submission fails, remaining submissions are skipped. Quote `$` paths for your shell, and put code starting with `-` after `--` (`dnx 2dog repl exec -- -1 + 2`).

Values go to stdout; compile errors, exceptions, and Godot logs go to stderr. Synchronous `Console.WriteLine` and `GD.Print` output from the submission is captured; later output stays on the host console.

All sessions share the engine thread, so synchronous work pauses the game. Cancellation is cooperative – pass `ct` to waits like `Task.Delay`, or they keep running and hold the session busy after exit `124`. `2dog repl sessions` reports each session's mode, selected node, worlds, and activity (node/world details are unavailable while the engine thread is busy). `2dog repl close <session>` cancels the session, closes its worlds once non-cooperative work finishes, and discards its variables. Attaching with `2dog repl` gives each terminal its own session that ends on disconnect.

| Code | Meaning |
|------|---------|
| `0` | All submissions succeeded |
| `1` | Usage error |
| `2` | Host unavailable, connection broken, or request refused |
| `3` | Submission failed; later submissions did not run |
| `124` | Timeout expired or host did not answer |
| `130` | Canceled by Ctrl+C or session closure |

## Examples

```bash
dnx 2dog repl                                          # attach interactively
dnx 2dog repl exec -s agent --timeout 30 'cd scene'
dnx 2dog repl exec -s agent --timeout 30 '$Player.Position'
dnx 2dog repl exec -s agent --timeout 30 - <<'EOF'
var start = $Player.Position;
$Player.Position += Vector3.Up;
$Player.Position - start
EOF
dnx 2dog repl sessions
dnx 2dog repl close agent
```
