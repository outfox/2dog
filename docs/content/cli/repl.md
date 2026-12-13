---
title: 2dog repl
description: "Reference for 2dog repl: attach to a running REPL host or execute C# and node commands from scripts and agents."
tagline: "Learn how to drive a running game with C# from scripts and coding agents."
---

# `2dog repl`

With a [REPL host](/hosts/repl) running, open a second terminal in your
project directory. Run `dnx 2dog repl` for an interactive prompt, or
inspect the root's children with one command.

```bash
dnx 2dog repl exec 'root.GetChildren()'
```

## Command syntax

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

### Keep a selection across commands

By default, each `exec` call starts fresh. Name a session with `-s` to keep
its variables and node selection between calls.

```bash
dnx 2dog repl exec -s inspect 'cd scene'
dnx 2dog repl exec -s inspect 'here.GetChildren()'
dnx 2dog repl close inspect
```

Use `dnx 2dog repl sessions` to see the mode, selected node, scratch worlds
and activity. Node and world details may be unavailable while the engine
thread is busy. An interactive terminal has its own session that ends
when you disconnect.

### Run a script

Consecutive C# statements run together without a frame between them. A
line without a trailing semicolon ends the submission and prints its value.
`#load "file.csx"` runs as one submission. Shell and `:` commands run
separately. A failure skips the remaining submissions.

Quote `$` paths so your shell passes them through. Put an expression
starting with a minus sign after `--`, as in `dnx 2dog repl exec -- -1 + 2`.

Results go to standard output. Compile errors, exceptions and Godot logs
go to standard error. The client captures synchronous `Console.WriteLine`
and `GD.Print` calls. Later messages appear in the host console.

### Stop a long-running command

All sessions share the engine thread. Synchronous work pauses the game.
Pass `ct` to waits such as `Task.Delay` so the code can respond to
cancellation. Otherwise it can keep the session busy even after the
client returns code `124`.

`:exit` ends the request and leaves a named session open. Closing a
session cancels its work and discards its variables. Its scratch worlds
close once any remaining work finishes.

### Exit codes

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
